# interpreter-core Specification

## Purpose
Define the VB6 language runtime built into the IDE: what it executes, how faithfully, and where it stops.

The interpreter exists so that pressing Run does something real. A VB6 developer evaluating the IDE will type
a few lines and run them within minutes, and an engine that dies on the second non-trivial line answers the
question badly. It is not a reimplementation of the full VB6 runtime and does not try to be — that is the job
of a full language engine behind the replaceable backend seam. What it is, within the surface it covers, is
genuinely faithful rather than approximate, because a runtime that is *nearly* right about arithmetic is
worse than one that is obviously incomplete.

> **Known divergences.** The requirements below state intended behaviour. "Unimplemented language surface SHALL
> fail clearly" is not fully met. In each of the cases below, something HexIDE lacks is raised as an error a
> handler can trap, so under `On Error Resume Next` the statement is skipped and the program carries on:
>
> - **Unmeasured member-call receiver kinds.** Some fall-throughs still raise a run-time error without a number.
>   The measured non-object Variant, Nothing and Collection paths are covered by #257; a form member through
>   Object likewise raises 438 when absent.
>
> `For Each` walks arrays, a Collection, a form or its Controls, Forms, TabStrip Tabs, ImageList Images, ListView
> ListItems, ColumnHeaders and ListSubItems, TreeView Nodes and control arrays (CommonDialog retains #4148's
> restrictions). User classes dispatch their -4 enumeration member (#4679).
> A UserControl or an unsupported proxy reaches the interpreter's not-implemented refusal.
>
> Separately, some of the engine's own refusals carry no message of their own. Such a run does end, and its dialog
> quotes the statement that reached the refusal, where that statement is known.
>
> The requirement is stated as intended rather than written down to match the code, because the code is wrong
> here, not the intent.

## Requirements

### Requirement: InputB reads bytes without code-page conversion

The interpreter SHALL implement InputB and InputB$ for Binary and Input files according to
[#4895's VB6 SP6 native/p-code measurements](https://github.com/hexide-io/HexIDE/issues/4895)
([oracle PR #4896](https://github.com/hexide-io/HexIDE/pull/4896)). The result SHALL be a String
holding exactly the bytes read, including odd byte counts and unchanged CR/LF bytes. File numbers
SHALL be accepted with or without `#`. InputB SHALL retain the existing refusal of named arguments.

#### Scenario: Binary bytes and positions
- **WHEN** InputB reads two bytes followed by one byte from `41 42 43` opened for Binary
- **THEN** the results contain `41 42` and `43`, with LenB/Len of 2/1 and 1/0
- **AND** Loc/Seek/EOF are 2/3/False and then 3/4/False
- **AND** a zero count reads nothing, while a negative count raises error 5 without moving or assigning

#### Scenario: Input bytes and end markers
- **WHEN** InputB reads from an Input file
- **THEN** it counts bytes, sharing Input's error 62 and positions at physical EOF or Ctrl+Z
- **AND** a failed read leaves the target unchanged
- **AND** an Output or Random file raises 54, and an unopened number raises 52

#### Scenario: Append checks the count before the mode
- **WHEN** InputB or InputB$ targets an Append file
- **THEN** the interpreter SHALL raise 54, or 5 for a negative count, without moving or assigning
- **AND** InputB on Output and Input on Output or Append SHALL also check a negative count before the mode
- **AND** these errors SHALL follow [#4927's native/p-code measurements](https://github.com/hexide-io/HexIDE/issues/4927) ([oracle PR #4942](https://github.com/hexide-io/HexIDE/pull/4942))

#### Scenario: A Binary file changes while open
- **WHEN** InputB reads a Binary file changed through another handle while it is open
- **THEN** the interpreter SHALL read the current contents through the file's own stream at its position, retaining the read-access check
- **AND** it SHALL use the current length, including growth, truncation and rewriting, whether or not the file's timestamp changed, as measured in #4927

#### Scenario: A Binary read past the end is refused
- **WHEN** a Binary read would run past the file's current end
- **THEN** the interpreter SHALL refuse with NotImplementedException naming #4927 before moving the position or assigning the result
- **AND** it SHALL NOT invent the stale bytes VB6 returns from its previous buffer contents

#### Scenario: A file changes while open
- **WHEN** an Input file changes through an external handle while open
- **THEN** InputB, Input, Line Input and Input # SHALL share one 512-byte buffer, filled from the requested byte as needed, retaining held bytes even past a new end (#4944)
- **AND** Seek SHALL empty it; EOF SHALL fill it when needed and report True only when no byte remains, retaining Ctrl+Z handling
- **AND** LOF SHALL report the current file length; a failed fill SHALL raise 62 with the position at the buffer's end
- **AND** EOF at the buffer's end SHALL refill it, as SHALL a Line Input looking for the LF after a CR in its last byte; LOF and a read ending exactly at the buffer's end SHALL NOT
- **AND** a fill that finds nothing SHALL end the file until a Seek: EOF SHALL stay True and reads SHALL raise 62, even after the file grows
- **WHEN** a Binary file changes through an external handle
- **THEN** Input, Line Input and Input # SHALL read current bytes, retaining the read-access check
- **AND** these behaviours SHALL match the native and p-code rows on oracle PRs #4942 and #4954

### Requirement: Missing Declare libraries off Windows

The interpreter SHALL collect Declare names, parameter lists, Lib strings and Sub/Function kinds without probing native libraries. It SHALL resolve a Declare using ordinary procedure visibility on every host. Off Windows, supported missing-library calls SHALL evaluate arguments once, retaining ByRef targets, then raise trappable error 53, `File not found: ` plus the Lib string.

#### Scenario: A missing DLL Function evaluates its argument

- **WHEN** a Function declared in `Lib "hexide-nosuch.dll"` is called off Windows with a counted argument under On Error Resume Next
- **THEN** the argument runs once and Err.Number is 53 with Err.Description `File not found: hexide-nosuch.dll`
- **AND** the result follows the measurements in [#4820](https://github.com/hexide-io/HexIDE/issues/4820)

#### Scenario: A native call remains deferred

- **WHEN** the host is Windows or the Lib string ends in `.dylib` or `.so`, or contains `.so.` (case-insensitive)
- **THEN** the interpreter SHALL evaluate the arguments and stop with an untrappable refusal naming the procedure, Lib string, any Alias and [#6383](https://github.com/hexide-io/HexIDE/issues/6383), as specified in [#7132](https://github.com/hexide-io/HexIDE/issues/7132)
- **AND** no library is loaded or probed

#### Scenario: A call through an Alias

- **WHEN** an off-Windows missing-library call goes through an Alias
- **THEN** Err.Number is 53 with Err.Description `File not found: ` plus the Lib string, as without an Alias
- **AND** the library fails before its entry point is sought, as measured in [#4820](https://github.com/hexide-io/HexIDE/issues/4820)

#### Scenario: A named-argument Declare call

- **WHEN** an off-Windows missing-library call passes a named argument
- **THEN** the argument is placed by name and runs once before error 53 with Err.Description `File not found: ` plus the Lib string, as measured in [#4869](https://github.com/hexide-io/HexIDE/issues/4869)
- **AND** an uncalled declaration still loads

#### Scenario: A parameterless Declare Function used without parentheses

- **WHEN** an expression names a parameterless Declare Function visible to the calling module
- **THEN** the interpreter SHALL resolve it as the same call with empty parentheses, following the VB6 SP6 measurements in [#6601](https://github.com/hexide-io/HexIDE/issues/6601)
- **AND** both forms reach the same missing-library error or native-call refusal

### Requirement: Unqualified calls to unread libraries

If an unqualified call reaches the missing-procedure fallback for an unknown name and the project references an unread library, the interpreter SHALL stop with an untrappable refusal naming the procedure and explaining that it may come from that library. [#7132](https://github.com/hexide-io/HexIDE/issues/7132)

#### Scenario: An unresolved call in a project referencing DAO

- **WHEN** the project references unread DAO and `Set db = OpenDatabase("x")` finds no callable `OpenDatabase`
- **THEN** the interpreter refuses and names `OpenDatabase` and [#7120](https://github.com/hexide-io/HexIDE/issues/7120)
- **AND** without an unread library reference the call keeps "Sub or Function not defined"

### Requirement: For Each over a form uses its Controls collection

The interpreter SHALL use a form's `Controls` collection when `For Each` receives the form through an `Object`
variable, following the [VB6 SP6 measurement in #6404](https://github.com/hexide-io/HexIDE/issues/6404).

#### Scenario: A form is passed as Object
- **WHEN** a form holding two TextBoxes passes `Me` to a function's `ByVal target As Object` parameter
- **AND** the function enumerates `target` with `For Each`
- **THEN** the loop visits two controls

### Requirement: Change runs once the edit is done

A TextBox and an editable ComboBox SHALL raise `Change` for a key, a paste or a cut once the text and the caret are as the edit leaves them, and once for
each edit. What the program sets inside `Change`, the text or the selection, SHALL stay, and the next key SHALL go in there.
Setting `Text` to the text that's there SHALL change nothing: the caret and the selection stay, and `Change` isn't raised.
[VB6 SP6 measurements in #9038](https://github.com/hexide-io/HexIDE/issues/9038).

#### Scenario: A text written back as it is
- **WHEN** `Text1_Change` is `Text1.Text = UCase$(Text1.Text)`, and somebody types `123`
- **THEN** the text is `123` and the caret stands behind it

#### Scenario: Capitals while somebody types
- **WHEN** `Text1_Change` is `p = Text1.SelStart: Text1.Text = UCase$(Text1.Text): Text1.SelStart = p`, and somebody types `ab`, Left and `c`
- **THEN** the text is `ACB` and the caret stands behind the `C`

#### Scenario: Change reads the caret
- **WHEN** somebody types `s` into an empty box whose `Change` reads `SelStart`
- **THEN** it reads 1

### Requirement: A ComboBox has a selection

`SelStart`, `SelLength` and `SelText` of a Dropdown Combo and a Simple Combo SHALL read and set the selection in its text, with a TextBox's conversions and
errors. `SelText` SHALL raise `Change` once, even when the text stays the same, and leave no item selected. With the focus in the combo box, a `ListIndex` set from
code SHALL select all of the new text; when the focus leaves, nothing SHALL stay selected. On a Dropdown List each of the three SHALL raise 380.
[VB6 SP6 measurements in #9028](https://github.com/hexide-io/HexIDE/issues/9028).

#### Scenario: A combo box completes what's typed
- **WHEN** its `Change` sets `Text = "second": SelStart = 1: SelLength = 5` after an `s` was typed
- **THEN** "econd" is selected, and the next letter takes its place

### Requirement: A form's default member is its Controls collection

The interpreter SHALL read `Me("Text1")`, and an index on any other form, as `Controls("Text1")` on that form, by name or by position,
with `Controls`' errors. A second index SHALL select a control array's element, and SHALL raise 344 on a control. `Count` on a form SHALL be
`Controls.Count`. A value assigned to such a control SHALL reach its default property where the form is held `As Object`, `As Form` or in a
Variant, and SHALL be VB6's compile error where its type is known.
[VB6 SP6 measurements in #9027](https://github.com/hexide-io/HexIDE/issues/9027).

#### Scenario: A loop over numbered text boxes
- **WHEN** a form with the TextBoxes `Text1` to `Text3` reads `Me("Text" & i).Text` for `i` from 1 to 3
- **THEN** it reads each one's text

#### Scenario: A name that isn't there
- **WHEN** the form reads `Me("nope").Name`
- **THEN** it raises 730, "Control 'nope' not found"

### Requirement: A form's Controls collection has one order for enumeration and numeric indexing

The interpreter SHALL give `For Each` and `Controls(i)` the same order. At the form level and within each
container, it SHALL visit saved windowed controls in file order, with each container immediately followed by its
contents, then saved Labels, Shapes, Lines, Images and OLE containers in file order. Timers count as windowed.
It SHALL visit menus and their submenus after those controls. [VB6 SP6 measurements in #8004](https://github.com/hexide-io/HexIDE/issues/8004).

#### Scenario: A hand-written form interleaves control kinds
- **WHEN** a form file puts a Label before a Frame whose own Label precedes a CheckBox
- **THEN** the order is Frame, CheckBox, the Frame's Label, then the form's Label
- **AND** each saved array element takes its own block's place within its group

#### Scenario: The running program changes the controls
- **WHEN** the program loads an array element or adds a control
- **THEN** it joins the end of the collection, even when added into a container
- **AND** unloading an element removes it from the order
- **AND** `ZOrder` leaves the collection order as it was

### Requirement: For Each reports a failed enumeration to On Error

The interpreter SHALL raise run-time error 438, "Object doesn't support this property or method", when `For Each`
receives a single intrinsic or in-box OCX control, `Screen`, `App` or a `StdFont`, following [#7006](https://github.com/hexide-io/HexIDE/issues/7006).

#### Scenario: Resume Next after a failed For Each
- **WHEN** a multi-line `For Each` over a TextBox raises 438 under `On Error Resume Next`
- **THEN** the interpreter runs the body once with Err.Number 438 and a fresh Object loop variable holding Nothing
- **AND** an `Exit For` belonging to that loop raises 92 at its own statement
- **AND** `Next` raises 92 and ends the loop

### Requirement: For Each walks control-array indices captured at entry

The interpreter SHALL walk a control array in sorted index order, capturing the indices once and resolving each
element when reached, following [#4716's SP6 native/p-code measurements](https://github.com/hexide-io/HexIDE/issues/4716).
CommonDialog's existing enumeration restrictions remain unchanged.

#### Scenario: Controls change during the walk
- **WHEN** a new index is loaded during the loop
- **THEN** it is not visited
- **WHEN** an index captured at entry is unloaded before its turn
- **THEN** error 340 names that index; under On Error Resume Next the error is recorded and the walk continues at the next index
- **WHEN** that index is unloaded and reloaded before its turn
- **THEN** the replacement control is visited

### Requirement: For Each goes through any Variant or object

The variable of a `For Each` SHALL be any Variant or object that can be named: a variable, a Type's field at any depth, an array's element, one of a With's, and
each with its module's name, the project's or both in front. The interpreter SHALL work its place out at the header, after the collection, and again at each
`Next`, the one that ends the loop included. A Variant SHALL be Empty after the last item and an object Nothing. Anything else SHALL raise “For Each control
variable must be Variant or Object”, and `Next` and a loop inside another SHALL compare declarations as they do for a `For`.

An object over an array SHALL raise run-time error 424 at the header, and “For Each control variable on arrays must be Variant” where the array is declared.
Under `On Error Resume Next`, a place that can't be found at the header SHALL leave a loop that never started: its body runs once, and `Next` raises 92. An
error at `Next` SHALL end the loop, and `Resume` in a handler SHALL store the same item again.

An item of another class than the variable's SHALL raise 13 and leave the variable Nothing. A Variant parameter that stands for a variable that isn't a
Variant SHALL raise 13 for any item, and at the end, and leave what that variable holds. The interpreter SHALL read the variable before each store, so
that one declared As New makes an object there when it holds Nothing, and lets go of it at once.
[Oracle measurements (#9024)](../../../docs/vb6-fidelity-oracle/for-each-with-longer-names.md)

#### Scenario: The elements of an array take the items
- **GIVEN** `Dim w(3) As Variant` and `i` at 0
- **WHEN** `For Each w(i) In Array(7, 8)` runs `i = i + 1`
- **THEN** `w(0)` is 7, `w(1)` is 8 and `w(2)` is Empty

#### Scenario: A field of a Type holds the item
- **WHEN** `For Each t.V In col` runs over a Collection of two objects
- **THEN** the body reads each one's members through `t.V`, and `t.V` is Empty afterwards

#### Scenario: An object can't take an array's element
- **GIVEN** `o As Object` holds an object, and `a` is a Variant with an array
- **WHEN** `For Each o In a` runs under On Error Resume Next
- **THEN** the body runs once with `o` as it was, and the error is 92

#### Scenario: An item of another class
- **GIVEN** `c As Class1` holds an object, and the Collection has a Class2 first
- **WHEN** `For Each c In items` runs under On Error Resume Next
- **THEN** the body runs with `c` Is Nothing and `Err.Number` 13

#### Scenario: A Variant parameter that stands for an object variable
- **GIVEN** `Sub Walk(v As Variant, items)` is called with `keep As Object`, which holds an object
- **WHEN** `For Each v In items` runs in it under On Error Resume Next
- **THEN** the body runs once, the error is 13, and `keep` still holds its object

#### Scenario: Resume at Next loses no item
- **WHEN** `For Each w(i) In a` raises 9 at its second item, and the handler mends `i` and runs `Resume`
- **THEN** the body runs with the second item

### Requirement: For Each protects the array variable during enumeration

A `Let` or `Set` that would replace an array being walked by `For Each` SHALL raise run-time error 10 and
preserve the array, following the VB6 SP6 measurements in [#7998](https://github.com/hexide-io/HexIDE/issues/7998). That covers an array
variable and a Variant holding one, in a procedure, a module or the class's own code, and through a `ByRef` parameter. An array read through
an object SHALL be copied as the loop starts, so that no store into the object's own array is refused or shows in the loop.

#### Scenario: A nested loop and an aliased destination
- **GIVEN** an outer `For Each` walking a dynamic array after an inner loop over that array has finished
- **WHEN** a statement assigns another array to the variable directly or through a ByRef array parameter
- **THEN** error 10 is raised and the array keeps its bounds and elements

#### Scenario: A Variant contains the array
- **WHEN** a statement assigns an array, a number, Empty or Nothing to the Variant holding the array being walked
- **THEN** error 10 is raised and the Variant keeps its array

#### Scenario: The refused value is let go
- **WHEN** the refused statement made an object for the store
- **THEN** the object's last reference is released and its `Class_Terminate` runs

#### Scenario: An object's own array
- **GIVEN** `For Each x In h.V`, where `V` is a Public Variant of the object `h` holds
- **WHEN** the loop's body stores into `h.V`
- **THEN** the store succeeds and the loop goes on over the array it started with

#### Scenario: The loop releases the array
- **WHEN** `For Each` runs to completion or leaves through `Exit For`, `Exit Sub` or an error leaving the procedure
- **THEN** a subsequent assignment to the array variable succeeds

### Requirement: Load and Unload SHALL use the control array of the object they name

Where the operand of `Load` or `Unload` names an array element through an object, `Form2.Cmd(1)`, `Me.Cmd(1)`,
`f.Cmd(1)` or a With's `.Cmd(1)`, the interpreter SHALL load the element into, or unload it from, that object's array. It
SHALL NOT use an array or variable of the same name that the running code can see (#7852). It SHALL evaluate the object
once, and SHALL NOT read the element first. A form's elements loaded and unloaded from a module are
[measured](../../../docs/vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md).

#### Scenario: Two forms with an array of the same name
- **GIVEN** Form1 and Form2 each have `Cmd(0)`
- **WHEN** Form1's code runs `Load Form2.Cmd(1)`
- **THEN** Form2 has two elements and Form1 has one
- **WHEN** Form1's code has loaded its own `Cmd(1)` and runs `Unload Form2.Cmd(1)` with no such element on Form2
- **THEN** error 340 is raised and Form1's element stays

#### Scenario: A standard module
- **WHEN** a standard module runs `Load Form1.Cmd(1)`
- **THEN** Form1 has the element, though the module can see no `Cmd` of its own

### Requirement: The operators and built-in functions SHALL give VB6's value and type for every kind of value

Each arithmetic, comparison, bitwise and concatenation operator, and each built-in function on
[the grid's pages](../../../docs/vb6-fidelity-oracle/every-built-in-over-one-grid-of-values.md), SHALL give the value, the type or
the error number that VB6 SP6 gave as p-code, for every kind of value on the grid and for typed variables (#8138). It MAY differ in
a Double's last digits. A use of a String with an odd number of bytes that wasn't measured SHALL refuse with #1510.

#### Scenario: A typed argument beside a Null one
- **WHEN** `Left(Null, "b")` or `DateSerial(Null, 1, "")` runs
- **THEN** it raises 13, because typed arguments convert before the function looks at them, last to first
- **AND** `Left(Null, 1)` is Null and `DateSerial(Null, 1, 1)` raises 94

#### Scenario: Null beside an Error value or an array
- **WHEN** an operator has Null on one side and an Error value or an array on the other
- **THEN** it raises 13, where Null beside any other value it can convert is Null

#### Scenario: A String that names a Boolean
- **WHEN** `\`, `Mod` or a bitwise operator has "True" or "False" on one side, and either operand is a Variant
- **THEN** the String counts as -1 or 0, and `7 \ "True"` is the Integer -7
- **AND** with both operands typed, a number beside it raises 13, as `+`, `-`, `*` and `/` do beside a number always

#### Scenario: Round keeps its argument's type
- **WHEN** `Round` has a Byte, an Integer, a Long or a Currency
- **THEN** the result has that type, and a Boolean's or Empty's is an Integer

#### Scenario: Len of a typed variable
- **WHEN** `Len` or `LenB` has a typed variable, field or element that isn't a String
- **THEN** the size is an Integer, where the length of a String's or a Variant's text is a Long

#### Scenario: A number mask
- **WHEN** a number rounds to zero in its section of a `Format` mask
- **THEN** it shows no sign, and goes to the zero section where there is one
- **AND** a date whose serial is 46378 shows as 4-63-78 under `0-00-00`, its digits placed from the point outwards

### Requirement: Select Case SHALL compare the measured Variant intrinsics as Variants

The interpreter SHALL treat the results of `Round`, `CDec`, `DateDiff`, `DatePart`, `DateAdd`, `TimeSerial`, `RTrim`,
`StrConv`, `MidB` and `Command` as Variants, and those of `Int` and `Fix` as Variants when their argument is one (#7843,
[SP6 measurements](../../../docs/vb6-fidelity-oracle/a-typed-selector-and-a-variant-one.md#the-rest-of-the-intrinsics-and-a-test-for-doubles-2026-11-21-985-sp6)).
The results of `Environ`, `CurDir`, `Error`, `Partition`, `LeftB`, `RightB`, `Input`, `InputB`, and of an element read from `Split` or `Filter` itself, SHALL be
Variants too. A text that no Variant holds, a control's included, SHALL be compared with each Case as text (#8987,
[SP6 measurements](../../../docs/vb6-fidelity-oracle/a-typed-selector-and-a-variant-one.md#every-text-function-beside-a-number-2026-12-26-8987-make-native-and-p-code-sp6)).

#### Scenario: A String that looks like a number
- **WHEN** `RTrim("10")` is the selector of `Case Is > 9`
- **THEN** the Case matches, as numbers, where `Mid$("10", 1)`, a typed String, compares as text and doesn't

#### Scenario: The text of a control's item
- **WHEN** a TreeView's node has the text "abc" and `Tree.Nodes(1).Text` is the selector of `Case Is > 9`
- **THEN** the Case matches, as text

#### Scenario: A number against a String
- **WHEN** `Round(10.2)` is the selector of `Case Is > "-1"`
- **THEN** the Case matches, as text

### Requirement: Select Case and arithmetic retain measured result types

The interpreter SHALL read early-bound `Collection.Count` as a fixed Long. For measured arithmetic, scalar
comparisons and String `+`, results SHALL be fixed when both operands are typed and a Variant's when either
is a Variant. A Variant selector SHALL use the operators' numeric pair domains when both values are numeric
and the Case value is typed or a Variant. [VB6 SP6 measurements in #7946](https://github.com/hexide-io/HexIDE/issues/7946).

#### Scenario: Fixed results used by a Case test or multiplication
- **WHEN** a five-item Collection's `Count` is the selector of `Case Is < 5.4`
- **THEN** the Case does not match
- **WHEN** that Count is multiplied by a Long holding 500000000
- **THEN** the multiplication raises error 6
- **WHEN** `n` is an Integer holding 10 and `n / 2` is the selector of `Case Is < "10"`
- **THEN** the Case matches
- **WHEN** `(n = 10) * 20000 * 2` is evaluated
- **THEN** the multiplication raises error 6

#### Scenario: A Variant selector preserves its subtype
- **WHEN** `Chr(49) + "0"` is the selector of `Case Is > 9`
- **THEN** the Case matches
- **WHEN** `CVar(c)` is the selector of `Case Is < 5.00004` and `c` is Currency 5
- **THEN** the Case does not match
- **WHEN** a Variant holding `CSng(0.1)` is the selector of `Case 0.1`
- **THEN** the Case matches

### Requirement: A Boolean True SHALL be 255 in a Byte

Storing a Boolean True in a Byte SHALL store 255, whatever holds it: a variable, an element, a field, a `ByVal` argument, a function's
result, a constant or an optional parameter's default. `CByte` SHALL give 255 (#8238,
[SP6 measurements](../../../docs/vb6-fidelity-oracle/true-in-a-byte-and-a-number-past-the-date-range.md)). A -1 that is a number SHALL raise 6.
In `Select Case`, no Byte SHALL equal a Boolean True, as in p-code, while a range, `Is <` and a Variant's True take it as 255.

#### Scenario: A comparison stored in a Byte
- **WHEN** `n` is 5 and `b = (n = 5)` runs, with `b` declared `As Byte`
- **THEN** `b` is 255 and nothing is raised

#### Scenario: A number that is -1
- **WHEN** `b = CInt(True)` runs
- **THEN** error 6 is raised and `b` keeps its value

### Requirement: A number past the Date range SHALL raise 13 from a Variant and 6 otherwise

Storing a number outside the Date range in a Date, or giving it to `CDate`, SHALL raise 13 when it comes from a Variant, whatever its
type, and 6 when it comes from a typed variable or a literal (#8238, the same measurements).

#### Scenario: The same number both ways
- **WHEN** a Variant and a Long both hold 3000000, and each is stored in a Date
- **THEN** the Variant's raises 13 and the Long's raises 6

### Requirement: Numeric member reads retain their measured binding

The interpreter SHALL retain the declared numeric or Boolean type on the measured early-bound reads
of forms, intrinsic controls, CommonDialog, Screen, App and Err. This includes the measured default
member, control-array bounds and count, intrinsic Font members and drawing and scale results.
Late-bound reads SHALL yield Variants, including `Forms.Count` and member reads on `Forms` items.
[VB6 SP6 measurements for #8110](../../../docs/vb6-fidelity-oracle/a-number-property-read-by-name-has-its-declared-type.md).

#### Scenario: A typed control member
- **WHEN** `Form1.Text1.MaxLength` holds 9 and is the selector of `Case Is < "10"`
- **THEN** the Case matches after converting the text to Long
- **AND** `Form1.Text1.MaxLength * 400000000` raises error 6

#### Scenario: A late-bound control member
- **WHEN** `o As Object` holds the same TextBox and `o.MaxLength` is the selector of `Case Is < "10"`
- **THEN** the Case does not match

#### Scenario: A form reached through the Forms collection
- **WHEN** `Forms(0).BackColor` holds 9 and is the selector of `Case Is < "10"`
- **THEN** the Case does not match
- **AND** `(Forms(0).BackColor + 100) * 30000 * 30000` yields a Double

### Requirement: GoSub and computed branches execute at procedure-level labels

The interpreter SHALL execute GoSub, Return, On selector GoTo and On selector GoSub using nested passes of the procedure's top-level statement driver, following [#4726's measured rows G1–G35 and G41–G42](https://github.com/hexide-io/HexIDE/issues/4726). It SHALL preserve the existing label lookup and debugger gates.

#### Scenario: Return and procedure exit
- **WHEN** a GoSub routine executes Return
- **THEN** execution continues after the innermost pending GoSub
- **AND** Return with no pending GoSub raises trappable error 3, Return without GoSub
- **WHEN** the routine executes Exit Sub or reaches the procedure's end
- **THEN** the procedure ends, including when GoSub was inside a block

#### Scenario: Computed branch selection
- **WHEN** On selector GoTo or GoSub executes
- **THEN** the selector is evaluated once and narrowed as CInt, including half-to-even rounding and Null's error 94
- **AND** a selector below 0 or above 255 raises error 5; 0 or a selector past the label list falls through
- **AND** conversion overflow beyond Integer range raises trappable error 6, before the 0 to 255 check (#4880, oracle PR #4986)

#### Scenario: Error handling and stack exhaustion
- **WHEN** an error occurs in a nested pass
- **THEN** the procedure's handler and shared fault position govern Resume, without resetting the handler on pass entry
- **AND** a Resume in a nested pass reached from the active handler resumes the handler's error: Err is cleared, the handler traps again, and the pending GoSubs stay pending, so code a later Return comes back to runs outside the handler (#4880, oracle PR #4986)
- **WHEN** pending GoSubs reach HexIDE's 2,000-level cap or the execution stack guard fails
- **THEN** ordinary trappable error 28 allows the procedure's own handler to run, including Exit Sub and Resume Next

### Requirement: A procedure's error handler can resume inside a block

`Resume` SHALL retry the statement that raised and `Resume Next` SHALL continue at its successor inside the
block, following [#5972's measured rows](https://github.com/hexide-io/HexIDE/issues/5972) (oracle PR #5976).

#### Scenario: A fault inside a selected branch, loop iteration or With block
- **WHEN** the procedure's handler resumes a fault inside an If branch, Case body, loop body or With block
- **THEN** execution continues in the selected branch or current loop iteration, with its original With target
- **AND** the branch tests, selector, loop header and With target are evaluated only as ordinary execution reaches them

#### Scenario: Resume Next after a header fault
- **WHEN** a procedure's handler executes Resume Next after a fault in an If condition, Case test or pre-tested loop header
- **THEN** execution goes to the body guarded by that header, following the [#839 measurements](../../../docs/vb6-fidelity-oracle/resume-next-into-a-block.md)

### Requirement: Set checks intrinsic control classes before storing

Scalar slots declared as an intrinsic VB control class or Form SHALL retain that class, bare or
`VB.`-qualified. Set SHALL check the actual object rather than the right-hand side's declared type,
following [#1563's VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/issues/1563)
(native and p-code, oracle PR #4796).

#### Scenario: An incompatible intrinsic control preserves the previous reference
- **WHEN** a ListBox is assigned to a TextBox slot, directly or through Object or Variant
- **THEN** error 13 is raised before the store and the slot retains Nothing or its previous TextBox
- **AND** HScrollBar and VScrollBar are distinct classes, using the same names as TypeOf and TypeName
- **AND** an intrinsic control is refused with 13 by a Form or project-class slot

#### Scenario: Compatible controls and form references
- **WHEN** a control is assigned to its own class, Control, Object or Variant
- **THEN** the slot retains that same control
- **AND** a project form can be stored in a Form slot
- **AND** a form or project-class instance assigned to a control-class slot raises 13

#### Scenario: For Each uses the same store check
- **GIVEN** a form whose first control is a Timer
- **WHEN** `For Each t In Controls` runs with `t As TextBox` under On Error Resume Next
- **THEN** Err.Number is 13, the body runs once and t remains Nothing

#### Scenario: A scalar Control slot refuses measured non-control objects
- **GIVEN** a scalar variable declared `As Control` or `As VB.Control`
- **WHEN** Set assigns a form instance, a project-class instance, Collection, StdFont or a form's Controls collection
- **THEN** error 13 SHALL be raised before storing, retaining Nothing or the previous control reference
- **AND** the check SHALL inspect the object, including through Object or Variant
- **AND** rejecting another form SHALL NOT run its Load event
- **AND** intrinsic controls and Nothing SHALL still store, including a Timer through Object
- **AND** Control SHALL retain its late-binding view on reads

These scalar Control stores follow [#4864's SP6 native/p-code measurements](https://github.com/hexide-io/HexIDE/issues/4864)
(oracle PR #4866), including stores in standard modules. Other objects, UserControls, OCX controls,
control arrays/elements and parameters retain their existing behaviour pending measurement. Type
fields follow #3924’s measured checks, and array fields follow #4925’s measured checks. `As Form1` remains outside this slice.

### Requirement: A Let that reaches an intrinsic control SHALL set its default member

However a Let reaches an intrinsic control, the interpreter SHALL set the control's default member and keep the reference: by its name, through its form,
as an element of a control array, from Controls or Forms, through an object's or a module's variable, a Type's field or an element of an array of
objects. A Variant holding a control SHALL take the value in its place. Measured in the fidelity oracle's *A control set through its form, a field or an
array* (#8114, #790).

#### Scenario: Through a form or a control array
- **WHEN** `Form1.Text1 = 5`, `Me.Text1 = 5`, `Text2(1) = 5` or `Form1.Text2(1) = 5` runs, with `Text2` a control array
- **THEN** that box's Text is 5
- **AND** an index with no element raises 340

#### Scenario: An array of objects
- **WHEN** `a(1) = 5` runs and `a` was declared As Object, As Control or as a control's class
- **THEN** the default member of the control in `a(1)` is 5, and `a(1)` still holds the control
- **AND** an element that is Nothing raises 91, and one whose class has no default member raises 438

#### Scenario: Null
- **WHEN** Null is stored where the control's class is known: its own name, its form, a variable, a Type's field or an array declared as that class
- **THEN** 94 is raised
- **AND** 13 is raised through As Object, As Control, As Form or a Variant, and through an object's public variable whatever it is declared as

### Requirement: Let into an object target checks its declared view during execution

The interpreter SHALL refuse Let into a variable declared As Collection, or as a project class whose default member's first parameter is required, with "Argument not optional" when the statement executes. It SHALL apply the same check to a module property without Let, using the Get's declared type before running the getter. These outcomes are measured in [#4675](https://github.com/hexide-io/HexIDE/issues/4675).

#### Scenario: Early-bound target and an uncalled procedure
- **WHEN** a Let into such a target executes
- **THEN** the interpreter raises the compile-error exception even under On Error Resume Next
- **AND** a line in a procedure never called remains undiagnosed, unlike VB6's build check

#### Scenario: Late-bound default requires an argument
- **WHEN** an As Object target holds a project class whose default member requires its first argument
- **THEN** Let raises run-time error 449 and retains the object
- **AND** a Collection held As Object or a class without a default member raises 438
- **AND** a variable, a Type's field, an array's element or a class's field declared as an interface uses the interface's default member, to store
  into and to read, so one with none raises 438 (#7580)
- **AND** a parameterless project default member takes the value, through a module property as through a variable

#### Scenario: A module property has no Let accessor
- **WHEN** a class or Object getter returns Nothing
- **THEN** Let raises 91
- **WHEN** a Variant getter returns a non-object
- **THEN** Let raises 424
- **WHEN** a parameterless Variant getter in a standard module returns an object and the Let supplies no indexes
- **THEN** Let calls the held object's default Property Let when the default property takes no index, as through an Object variable
- **AND** a default requiring an argument raises 449
- **AND** a class without a default member or a Collection raises 438
- **AND** Nothing raises 91
- **AND** an object on the right-hand side, an index, a getter with parameters, or a class's or form's own Variant
  getter remains unmeasured and refused as not implemented (#7692)

The Variant object results follow [#7567's VB6 SP6 native and p-code measurements](https://github.com/hexide-io/HexIDE/issues/7567).

### Requirement: A reference SHALL stay the interface it was stored as
A reference to an object through an interface SHALL stay that interface's in an `Object`, a Variant, an array's element, a Type's
field, a Collection, a parameter and a result (measured, #7865:
[an interface reference held in an Object, a Variant or a Collection](../../../docs/vb6-fidelity-oracle/implements-and-interface-typed-variables.md#an-interface-reference-held-in-an-object-a-variant-or-a-collection-2026-12-22-7865-make-native-and-p-code-sp6)).
Something declared as a class or an interface SHALL ask the object for its own type instead.

#### Scenario: A member is looked for through an Object
- **GIVEN** `x As IGet` holds a `Class1`, which implements `IGet`, and `Set o = x` with `o As Object`
- **WHEN** the program reads `o.V`, or `CallByName(o, "V", VbGet)`
- **THEN** `IGet_V` runs, also where `Class1` has a `V` of its own
- **AND** a member that only `Class1` has is error 438
- **AND** `o = 5` goes to `IGet`'s default member, or is 438 where it has none, whatever `Class1` has

#### Scenario: The same object by both
- **WHEN** a Collection holds `x`, and the same object as a `Class1`
- **THEN** each item answers as what it was added as
- **AND** `Is`, `TypeName` and `TypeOf` answer for the object, which is the same

#### Scenario: An Object is handed to a ByRef parameter As an interface
- **GIVEN** `Sub Look(q As IShape)`, which does nothing, and `Set o = New Both` with `o As Object`
- **WHEN** the program calls `Look o`
- **THEN** `o` holds the same object as an `IShape` afterwards
- **AND** where the procedure ends in an error, `o` keeps what it held, as what it held it
- **AND** where the caller's variable can't hold what the procedure set, the call is error 13 and the variable keeps what it held

### Requirement: A Property Let SHALL get the object itself where it can take one

`x.P = h` and `x = h`, with `h` holding an object, SHALL be decided by the last parameter of the Property Let that runs (#8946). One
declared as a Variant or as any type of object SHALL get the object, Nothing included, and an object of another class is 13. One of a
plain type SHALL get the value of the object's default member. The same goes for a property with an index, a default property reached
through a variable, an array's element or a Property Get's result, a form's property, and one reached through an interface. A Let into a
class's Public variable reads the default member first, whatever the variable holds.

#### Scenario: A Variant parameter
- **GIVEN** a class with `Property Let P(ByVal v As Variant)`, and `h` holding an object whose default member is 5
- **WHEN** the program runs `x.P = h`
- **THEN** `TypeName(v)` is the object's class, and the default member isn't read

#### Scenario: A plain parameter
- **GIVEN** the same with `Property Let P(ByVal v As Long)`
- **WHEN** the program runs `x.P = h`
- **THEN** `v` is 5
- **AND** an object without a default member is 438, or 13 where `x` is an object variable

#### Scenario: Nothing
- **WHEN** `h` is Nothing
- **THEN** a Variant or object parameter gets Nothing, and a Long one is 91, or 13 where `x` is an object variable

#### Scenario: A default property with an index, at the first use of a variable declared As New
- **GIVEN** `Dim b As New Bag`, whose default property is `Property Let Item(ByVal k As Variant, ByVal v As Held)`
- **WHEN** the program runs `b("k") = h` before anything else has used `b`
- **THEN** the object is made and its property gets `h` itself
- **AND** an `h` of another class is 13, and the object isn't made

#### Scenario: A Function on the left side
- **GIVEN** `Function F() As Object`, which returns an object with `Property Let Value(ByVal v As Variant)` as its default member
- **WHEN** the program runs `F() = h`, or `M.F() = h` with F in the module M, outside F
- **THEN** F runs, and Value gets `h` itself
- **AND** `F() = 5` with F `As Long` raises VB6's "Function call on left-hand side of assignment must return Variant or Object"

#### Scenario: A ByRef Variant parameter that shares an object variable
- **GIVEN** `Sub S(v As Variant)`, called with a variable declared as a class or `As Object`
- **WHEN** S runs `v = h`
- **THEN** the default member of `h` is read, and the value goes to the default member of the caller's object
- **AND** the caller's variable still holds its object

### Requirement: Set through an undeclared member receiver

Without Option Explicit, Set through an undeclared receiver that defaults to Empty SHALL raise 424,
following [#5977's SP6 native and p-code measurements](https://github.com/hexide-io/HexIDE/issues/5977).

#### Scenario: Set assigns a member of an undeclared receiver
- **WHEN** `Set zz.O = New Collection` runs under On Error Resume Next and `zz` is undeclared
- **THEN** Err.Number is 424 and execution continues

### Requirement: An assignment through a name nothing declares

Under Option Explicit, a Let or Set whose target starts with a name that nothing declares SHALL raise "Variable not
defined", with a member, a chain of members or `!` after the name, and so SHALL a Mid statement into such a name. A name
that nothing declares and that has an argument, as in `itms(3) = 5`, SHALL raise "Sub or Function not defined" with or
without Option Explicit. Neither SHALL be trappable. The name on the left SHALL find what a read of it finds, so a form's
own members count as declared in its code. These follow
[#8527's SP6 measurements](https://github.com/hexide-io/HexIDE/issues/8527).

#### Scenario: A property of a misspelt control
- **WHEN** `lblCont.Caption = "x"` or `Set lblCont.Picture = Nothing` runs in a module with Option Explicit, and the control is `lblCount`
- **THEN** the interpreter raises "Variable not defined", and On Error Resume Next doesn't go on past it

#### Scenario: An element of a misspelt array
- **WHEN** `itms(3) = 5` runs and nothing declares `itms`
- **THEN** the interpreter raises "Sub or Function not defined", with or without Option Explicit

#### Scenario: The form's own ActiveControl on the left
- **WHEN** a form's code runs `ActiveControl.Text = "x"` while a TextBox has the focus
- **THEN** the TextBox takes the text

### Requirement: Type fields hold measured object types and accept indexed Set targets

Type fields declared as Object, Collection, project classes, StdFont, TextBox, Control, Form or StdPicture SHALL start as Nothing and hold references. Set SHALL check the declared object type before replacing the slot; record copies SHALL share references in independent slots. These outcomes follow [#3924's SP6 native/p-code measurements](https://github.com/hexide-io/HexIDE/issues/3924).

#### Scenario: A control library's type by its short name
- **WHEN** a variable, a parameter, a Function's result or a Type's field is declared as a type of a control library that the project references, such as MSFlexGrid, Slider, ListItem or Node, with the library's name or without
- **THEN** it SHALL start as Nothing, hold an object of that type and raise 13 for another
- **AND** a name that two libraries have SHALL be the first one's in the project, and a class of the project's own SHALL come before both ([measured](../../../docs/vb6-fidelity-oracle/control-library-types-by-their-short-names.md))

#### Scenario: An object field type remains unmeasured
- **WHEN** a scalar field declares another recognised object type, including ADODB.Connection
- **THEN** the interpreter SHALL refuse it as not implemented pending measurement

#### Scenario: A Set target remains unmeasured
- **WHEN** Set reaches another scalar field, a fixed-length String field, a non-Integer scalar-array element or a typed scalar array held in a Variant field
- **THEN** the interpreter SHALL keep the explicit not-implemented refusal naming #3924
- **AND** an As New scalar-field Set retains that refusal

#### Scenario: A held built-in object receives Let
- **WHEN** a Let assigns to a held TextBox or StdFont field
- **THEN** it writes Text or Name respectively without replacing the object
- **AND** Let into either field while Nothing raises 91

#### Scenario: Set through an indexed record or array field
- **WHEN** Set targets an object field through a fixed, nested or dynamic Type-array element
- **THEN** it updates the owned record and leaves other records untouched
- **AND** ReDim Preserve retains surviving references
- **WHEN** Set targets an element of an object or Variant array field, or of an array held in a Variant field
- **THEN** it stores the reference, applying an object array's declared-type check
- **AND** an out-of-range subscript raises 9, and indexing an Empty Variant field raises 13
- **AND** a plain Variant field accepts an object or Nothing through Set

#### Scenario: A target cannot hold an object reference
- **WHEN** Set targets an Integer, variable-length String or nested-Type field, or an Integer-array field element
- **THEN** the interpreter raises the compile-error exception with "Object required"
- **WHEN** a field declares an unknown type
- **THEN** it raises the compile-error exception with "User-defined type not defined"
- **AND** Put refuses a record containing a StdFont field as an object-containing record

### Requirement: A running form accepts Icon assignments

A running form's default instance SHALL accept icon pictures or Nothing through Set or Let on Icon, bare or through Me or the form's name, without reading the picture's default Handle, following [#4603's SP6 measurements](https://github.com/hexide-io/HexIDE/issues/4603). Native handles and New instances remain outside this slice.

#### Scenario: Assign an icon or a bitmap
- **WHEN** a program assigns an icon picture to the form's Icon
- **THEN** Icon returns the same picture, Type 3, and the window displays it, replacing any previous icon hook
- **WHEN** it then assigns a bitmap picture
- **THEN** trappable error 380, Invalid property value, leaves Icon unchanged

#### Scenario: Empty pictures and Nothing clear the property differently on screen
- **WHEN** a program assigns LoadPicture() to Icon
- **THEN** Icon returns that empty picture, Type 0, and the window keeps its previous icon state
- **WHEN** a program assigns Nothing to Icon
- **THEN** Icon returns an empty Picture, Type 0, not Nothing, and the window takes the saved (None) state: Windows' generic icon on a sizable form and no caption icon on a Fixed Dialog
- **AND** a subsequent LoadPicture() leaves that window state unchanged

#### Scenario: Reads before assignment
- **WHEN** a program reads a default or saved icon before assigning Icon
- **THEN** the interpreter SHALL return its original icon picture with Type 3, as measured for the default icon in [#3924](https://github.com/hexide-io/HexIDE/issues/3924); a saved icon reads the same way, reasoned rather than measured
- **AND** reading a saved (None) before assignment remains unmeasured and refused as not implemented


### Requirement: Unparsable conditional directives remain ordinary lines

The interpreter SHALL treat an `#If`, `#ElseIf` or `#Const` whose expression does not parse, including a date
literal that names no date, as an ordinary line, following [#5884's SP6 native and p-code measurements](https://github.com/hexide-io/HexIDE/issues/5884).

#### Scenario: Inactive code skips the ordinary line
- **WHEN** such a line is in an inactive branch
- **THEN** it is skipped with that branch and opens no conditional block
- **AND** a later orphaned directive is reported before ordinary code is parsed

#### Scenario: Active code reports the scope's syntax error
- **WHEN** such a line is active and no directive structure error takes precedence
- **THEN** it reports "Expected: expression" at module level or "Syntax error" inside a procedure, on that line

#### Scenario: A stray directive has its own message
- **WHEN** an `#Else`, `#ElseIf` or `#End If` has no preceding `#If`
- **THEN** `#Else` reports "An # Else clause must be preceded by an # If"
- **AND** `#ElseIf` reports "An # ElseIf must be preceded by an # If or # ElseIf and followed by an # Else or # EndIf"
- **AND** `#End If` reports "An # ElseIf, # Else, or # EndIf must be preceded by an # If clause"

### Requirement: Predefined conditional constants follow the project target and host

Interpreter runs and default code-window greying SHALL select predefined constants by the project's
`[HexIDE] Targets=RDCore`, then its VBA7 bitness and host, following
[#4821](https://github.com/hexide-io/HexIDE/issues/4821). The key SHALL NOT choose a run engine. Besides the
constants, `Targets=RDCore` SHALL switch on the run-time additions of the next requirement
([#4967](https://github.com/hexide-io/HexIDE/issues/4967)). Module `#Const` definitions SHALL shadow project
`CondComp` arguments, which SHALL shadow predefined constants.

#### Scenario: Recorded host tables
- **WHEN** the target and host are one of the following rows
- **THEN** the constants are the numeric 0 or 1 values shown, with undefined names omitted
- **AND** the external backend table mirrors SDK `PredefinedConditionalConstants.cs` (`Of`) at version 0.1.11-alpha ([#4890](https://github.com/hexide-io/HexIDE/issues/4890)), omitting `DEBUG`, on HexIDE's 64-bit hosts

| Target | Host | Win16 | Win32 | Win64 | Mac | Linux | Is64BitEnv | VBA6 | VBA7 |
|---|---|---|---|---|---|---|---|---|---|
| `Targets=RDCore` | Windows | 0 | 1 | 1 | 0 | 0 | 1 | 1 | 1 |
| `Targets=RDCore` | macOS | 0 | 0 | 1 | 1 | 0 | 1 | 1 | 1 |
| `Targets=RDCore` | Linux | 0 | 0 | 0 | 0 | 1 | 1 | 1 | 1 |
| VBA7 64-bit | macOS | 0 | 0 | 1 | 1 | undefined | undefined | 1 | 1 |

For `Targets=RDCore`, the IDE-wide `RDCoreWin64OnlySetOnWindows` setting SHALL change only macOS's `Win64` to 0
when true ([#5036](https://github.com/hexide-io/HexIDE/issues/5036)). It SHALL default to false and be profile-settable.
The setting SHALL have no effect without that target. Each run SHALL capture its value at startup;
a settings change SHALL apply to the next run. The legacy project key SHALL be ignored.
`Linux64` SHALL be undefined unless the project or module defines it.

#### Scenario: Default targets and unmeasured hosts
- **WHEN** a 64-bit VBA7 project has no target key on macOS
- **THEN** it uses the measured Excel for Mac 16.115 row above
- **AND** unmeasured 32-bit VBA7 on macOS and VBA7 on Linux retain their Windows tables
- **AND** VB6 retains its existing table on every host

#### Scenario: A contributed RDCore project opens
- **WHEN** a contributed project is opened from a path ending in `.rdproj` (#5404)
- **THEN** its predefined constants follow the external backend target
- **AND** its code windows show no view-as selector, because RDCore's language server greys their modules (#5813, #6263)
- **AND** the project's run offers are unchanged

#### Scenario: A portable pause avoids a Windows Declare
- **WHEN** a project selects `Targets=RDCore` on macOS with `RDCoreWin64OnlySetOnWindows` enabled, or on Linux with either setting value, and tests `#If Win32 Or Win64 Then`
- **THEN** execution and default editor greying select its `#Else` Timer loop
- **AND** on macOS the default RDCore table, or `VbaBitness=64` with no target key, selects its Windows Declare branch
- **AND** on Windows either setting value selects the Windows Declare branch

#### Scenario: Program definitions override the selected target
- **WHEN** a project argument defines `Mac=0` for the external backend target on macOS
- **THEN** `#If Mac` is false
- **AND** a module's `#Const Mac=1` overrides that argument

### Requirement: An RDCore target takes RDCore's run-time additions

A run targeting RDCore (`[HexIDE] Targets=RDCore` or a contributed `.rdproj`) SHALL support PNG in `LoadPicture`
and Image, Label and PictureBox `Opacity` (#4967, [#4982](https://github.com/hexide-io/HexIDE/issues/4982)).
Other projects SHALL keep VB6's behaviour. These additions SHALL follow measured RDC behaviour, never RDCore's
source. The run SHALL select them centrally from the project's target, never from a particular program.

#### Scenario: LoadPicture reads a PNG
- **WHEN** a run that targets RDCore calls `LoadPicture` on a PNG file
- **THEN** it SHALL return a bitmap picture of `Type` 1, sized in HIMETRIC at 96 DPI
- **AND** an Image or a PictureBox given it SHALL show it, and its `Picture` SHALL read it back
- **AND** a PNG cut short that keeps its signature and a whole IHDR SHALL load as a `Type` 1 picture of the size IHDR
  declares, and one cut shorter SHALL raise 481
- **AND** a VB6 or VBA project's `LoadPicture` SHALL still refuse a PNG with 481
- **AND** a Panel's picture and the designer's Load Picture SHALL refuse a PNG in every project

#### Scenario: An Image's Opacity
- **WHEN** a run that targets RDCore reads or sets an Image's `Opacity`
- **THEN** it SHALL be a Double that reads 1 on a new Image, and a value from 0 to 1 SHALL be kept as given
- **AND** a value outside 0 to 1 SHALL raise 380 and keep the value before it
- **AND** a form file's `Opacity` line SHALL be read, and an element made by `Load` SHALL take its template's
- **AND** a form file's value outside 0 to 1 SHALL be ignored with no error, leaving 1
- **AND** the Image SHALL draw its picture blended over what is behind it, with `Opacity` as its alpha, as RDC does
- **AND** in a VB6 or VBA project `Opacity` SHALL be refused as any member an Image lacks is

#### Scenario: A Label's or PictureBox's Opacity
- **WHEN** a run that targets RDCore reads or sets a Label's or PictureBox's `Opacity`
- **THEN** it SHALL be a Double, defaulting to 1, accepting 0 to 1, and raising 380 outside that range while keeping its previous value
- **AND** a form-file value in range SHALL be read; an out-of-range value SHALL be ignored without error, leaving 1
- **AND** an opaque BackColor (220, 40, 40) over a white form at 0.5 SHALL draw (238, 148, 148), as measured under RDC on Linux in #4982
- **AND** hiding and showing a PictureBox SHALL preserve its Opacity and restore its drawing at that alpha
- **AND** PictureBox `CallByName` Get/Let SHALL reach the same property, coercing a String and accepting case-insensitive names; Set SHALL raise 438 without changing the value
- **AND** VB6 and VBA projects SHALL refuse the member and ignore the form-file line
- **AND** transparent Labels, children inside a translucent PictureBox, overlapping controls, and Windows/macOS drawing remain unmeasured and retain today's Avalonia drawing

### Requirement: Measured 32-bit VBA7 integer support

The runtime SHALL start projects targeting `VbaBitness.Bit32` with the Excel x86 behaviour recorded in
[#4399](https://github.com/hexide-io/HexIDE/issues/4399) (measuring PR #4398). LongPtr declarations,
parameters, results, Consts and UDT fields SHALL use Long, CLngPtr SHALL convert as CLng, and DefLngPtr
SHALL select Long. LongLong and CLngLng SHALL retain the VB6 unknown-name errors; DefLngLng SHALL
retain the VB6 refusal (its x86 diagnostic text is unmeasured). The lexer SHALL keep ^ solely as the
power operator and Declare SHALL accept either presence or absence of PtrSafe (measured without PtrSafe
for an As Long result and with it for As Long and As LongPtr; As LongPtr without it is reasoned).

#### Scenario: 32-bit constants
- **WHEN** a project targets 32-bit VBA7 and has no predefined constants target
- **THEN** VBA6, VBA7 and Win32 are numeric 1, and Win64, Win16 and Mac are numeric 0

#### Scenario: 32-bit pointer integer
- **WHEN** a LongPtr variable holds 5 in a 32-bit project
- **THEN** TypeName is Long, VarType is 3 and LenB is 4
- **AND** CLngPtr(2.5) returns Long 2, while CLngPtr("2147483648") raises 6

### Requirement: Measured 64-bit VBA7 integer support

The runtime SHALL implement the 64-bit VBA7 rows measured in
[#4302](https://github.com/hexide-io/HexIDE/issues/4302) (measuring PRs #3965 and #4383), selected by `VbaBitness.Bit64`.
VB6 SHALL retain its measured errors and user-name precedence (measuring PR #4247), at execution where
necessary. Unmeasured LongLong array bounds, For counters and UDT layouts SHALL refuse naming #1548.

#### Scenario: Single with LongLong
- **WHEN** a 64-bit project adds CLngLng(5) and CSng(1)
- **THEN** the value is Double 6

#### Scenario: Variant overflow
- **WHEN** a Variant holding LongLong 9223372036854775807 is incremented
- **THEN** it becomes Double without error, while the measured typed overflow raises 6

#### Scenario: Adjacent type character in a 64-bit project
- **WHEN** a 64-bit project evaluates `5^-1`
- **THEN** it subtracts 1 from LongLong 5 and returns LongLong 4
- **AND** `2^3` is a syntax error, while `2 ^ 3` returns Double 8

#### Scenario: Decimal comparison retains precision
- **WHEN** a 64-bit project compares CLngLng("9007199254740993") with CDec("9007199254740992")
- **THEN** equality is False, through the exact Decimal domain

#### Scenario: Unmeasured operand coercion range
- **WHEN** a 64-bit project uses an operand whose rounded value is outside the signed 64-bit range with LongLong in integer division, Mod or a bitwise operation
- **THEN** the runtime refuses the unmeasured coercion naming #1548 rather than guessing a value or diagnostic

#### Scenario: User-defined conversion name
- **WHEN** either a VB6 or a 64-bit VBA7 project defines Function CLngLng
- **THEN** a call uses the user function before the built-in

### Requirement: Control event declarations are checked when a form starts

Before a form's declarations or Initialize run, the interpreter SHALL compare its collected control event Subs with the control class's event argument counts, plus one for an array element. An element's first parameter SHALL be ByRef Integer by effective type, including suffixes and DefType. A parameter declared by reference where the event passes the argument `ByVal` SHALL fail the check (#6457). Names, the event's own argument types, and `ByVal` on an event argument passed by reference SHALL NOT be checked; that last is measured only for an element's Index.
The same check SHALL cover `Click` on menus, which declares zero event arguments.
A `Sub` whose body holds only whitespace and line breaks SHALL pass the check when its parameter count differs, or
when it takes by reference an argument the event passes `ByVal`, and the interpreter SHALL then run nothing when that
control's event is raised. A comment or `Rem` line SHALL count as
content. [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/control-arrays.md#when-f5-checks-an-event-procedures-declaration-an-empty-one-isnt-and-a-menus-click-is-2026-12-03-6284-ide-sp6),
[and for blank lines, comments and `Rem`](../../../docs/vb6-fidelity-oracle/control-arrays.md#what-counts-as-an-empty-procedure-for-f5s-declaration-check-2026-12-04-6318-ide-sp6) (#6318).


#### Scenario: An element retains a scalar handler
Measurements: [#4205](https://github.com/hexide-io/HexIDE/issues/4205), oracle PR #4358.
- **WHEN** execution enters a form with `Command1` carrying `Index = 0` and `Sub Command1_Click()`
- **THEN** it raises `Procedure declaration does not match description of event or procedure having the same name` as a compile error before the form's own code runs
- **AND** the error carries the form module and the handler declaration's line, and the log names the procedure

#### Scenario: A renamed or implicitly Integer index parameter
- **WHEN** the element's Click handler takes `i As Integer`, `Index%`, or `Index` under `DefInt I`, by reference
- **THEN** the handler accepts the event and receives Integer 0 when that element is clicked

#### Scenario: A menu Click declaration has the wrong argument count
Measurements: [#6284](https://github.com/hexide-io/HexIDE/issues/6284), oracle PR #6319.
- **WHEN** execution enters a form with `Sub mnuFile_Click(X As Integer)` for a standalone menu or `Sub mnuItem_Click()` for a menu element with `Index = 0`, and the handler has a statement
- **THEN** it raises the same compile error at the handler declaration before the form's own code runs

#### Scenario: A handler takes by reference what the event passes ByVal
Measurements: [#6457](https://github.com/hexide-io/HexIDE/issues/6457), [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/a-listview-handler-declared-without-byval.md#a-listviews-itemclick-handler-declared-without-byval-2026-12-07-6457-ide-and-make-sp6).
- **WHEN** execution enters a form whose `Sub ListView1_ItemClick(Item As MSComctlLib.ListItem)` holds a statement
- **THEN** it raises the same compile error at the handler declaration before the form's own code runs
- **AND** the same handler with an empty body lets the form run

#### Scenario: An empty handler has the wrong argument count
- **WHEN** execution enters a form whose `Sub Text1_Change(X As Integer)` holds only an empty line, and `Text1`'s text then changes
- **THEN** the form's own code runs, and no error is raised when Change fires


### Requirement: What an event passes by reference SHALL be a variable of its declared type
`Cancel` in `QueryUnload`, `Unload` and a TabStrip's `BeforeClick`, and `KeyAscii` and `KeyCode`, SHALL be an Integer while the
event runs, and `Cancel` in `Validate` a Boolean. VB6 SP6 was measured with 24 values in each of these events, native code and
p-code alike ([#8990](https://github.com/hexide-io/HexIDE/issues/8990)).

#### Scenario: A value of another type is put into it
- **WHEN** a handler runs `Cancel = True` in `Form_Unload`, or `KeyAscii = "66"` in `Text1_KeyPress`
- **THEN** the parameter SHALL hold Integer -1, or Integer 66, there and in a procedure it is handed on to by reference
- **AND** `Cancel = 0.25` SHALL let the form unload, since it holds 0 by then

#### Scenario: A value that can't be converted is put into it
- **WHEN** a handler runs `KeyAscii = 100000`, `KeyAscii = "abc"` or `KeyAscii = Null`
- **THEN** the statement SHALL raise 6, 13 or 94, and the parameter SHALL keep the value it had

### Requirement: Source-class default members SHALL resolve at async value boundaries

The engine SHALL collect the name and kind of a source class's default member and read its Function,
Property Get or module-level variable without arguments where async execution needs a value (#174).
This includes scalar expressions, builtin value arguments, Let, ByVal scalar parameters, conditions,
Select Case, For bounds, Print and async array subscripts. CVar, TypeName, IsObject and ByVal Variant
SHALL keep the object itself. Measurements are recorded in
`docs/vb6-fidelity-oracle/an-object-used-as-a-value.md`, `cvar.md`,
`attribute-lines-inside-a-procedure.md` and `subscripts-bounds-and-a-method-called-from-class_initialize.md`.

#### Scenario: Function versus Property Get through a Variant
- **WHEN** a Variant holds a class whose Function default returns Long 42
- **THEN** Format, Abs and Not raise 450
- **AND** the same uses with a Property Get default return "42", Long 42 and Long -43 respectively
- **AND** typed Not of the Function-default class returns Long -43

#### Scenario: Default value and object identity
- **WHEN** a Widget default returns Long 42
- **THEN** Let into a scalar or Variant reads 42 and a ByVal Variant retains the Widget object
- **AND** a Function Case value against Empty or Null raises the IDE's 450

#### Scenario: Unmeasured default-member uses
- **WHEN** a scalar default is a Sub, requires arguments but is given none, returns an object, a typed Function default reaches Format or Abs, or a default reaches a later Format argument
- **THEN** execution refuses untrappably naming #174
- **AND** default writes without arguments, array bounds, control-array indexes and synchronous helper reads retain their refusals

#### Scenario: A default member that is Null

- **WHEN** an object or a control whose default member is Null, as a DTPicker's is without a date, is given to `Year`, `Str`, `Hex`, `IIf` or `Switch`, or stands as a condition
- **THEN** 94 is raised, where a plain Null gives Null or counts as False
- **AND** `Trim`, `UCase`, `Left` and `DateAdd` give Null for either ([measured](../../../docs/vb6-fidelity-oracle/an-object-used-as-a-value.md))

### Requirement: The numbers of a date or a time SHALL count by their values

A String read as a date or a time SHALL give the date it gives in VB6 however many zeros its numbers begin with, and a month's name with one number SHALL be that
day of the month in the current year, or the first of the month in that year where the month has no such day.

#### Scenario: Zeros in front of a number in a date

- **WHEN** `CDate`, `DateValue`, `TimeValue` or `IsDate` is given `"001/02/2000"`, `"1:030"` or `"0.00001"`
- **THEN** each number counts by its value, so the last is one minute past midnight ([measured](../../../docs/vb6-fidelity-oracle/a-string-read-as-a-date.md))

#### Scenario: A month's name and one number

- **WHEN** `CDate` is given `"Jan 2"`, `"31 February"` or `"Jan 00"`
- **THEN** it gives 2 January of this year, 1 February 2031 and 1 January 2000

### Requirement: Only what VB6 reads as a date SHALL be one

A String with a day of the week or a time zone in it SHALL be no date in any region, for `CDate`, `DateValue`, `TimeValue`, a store into a Date and `IsDate` alike.
Otherwise a String SHALL be the date VB6 takes it for in the user's region, by the order, the separators and the names that region writes its own dates with
([measured in 37 regions](../../../docs/vb6-fidelity-oracle/a-string-read-as-a-date.md)). A date that `CStr` writes SHALL read back in every region, but for a time alone where a dot separates
the parts of both, which is a date as in VB6 (measured in Finland).
Where the user has changed Windows' short date, the order SHALL be that of the day, the month and the year in it, and a day of the week, a word or another sign in it SHALL change nothing else.
A date that `CStr` writes SHALL read back then too, though VB6 refuses one with a day of the week in it.

#### Scenario: A weekday or a time zone
- **WHEN** a program asks `IsDate("Monday, January 5, 2026")`, `IsDate("2026-01-05T10:30:00")` or `IsDate("5/1/2026 10:30 -07:00")`
- **THEN** the answer is False, and `CDate` raises 13

#### Scenario: A day of the week in Windows' short date
- **GIVEN** the short date `ddd M/d/yyyy` in the United States
- **WHEN** `CDate("1/5/2026")` runs
- **THEN** it gives 5 January 2026

#### Scenario: A year first, and an hour past 12 with AM
- **WHEN** `CDate` is given `"99/5/2"`, `"23:05 AM"` or `"5 Sept 2026"`
- **THEN** it gives 2 May 1999, 23:05 and 5 September 2026

#### Scenario: The region decides what a dot separates
- **WHEN** `CDate("5.1")` runs in Germany, in the United Kingdom and in Hungary
- **THEN** it gives 5 January of this year, 05:01 and 05:01

### Requirement: An index goes to what the member holds

An index given to a class's or a form's Public variable, or to a Property Get or Function without parameters, SHALL go to what that holds. Through a
variable declared as the class, an object's default member SHALL take it, an array SHALL give its element, Nothing SHALL raise 91 and any other value 13. A
member declared with a scalar type SHALL give VB6's compile error.

A store through such an index SHALL change the object that takes it. Where the member holds an array, the index SHALL be checked and the array left as it
was, since reading the member copies it. `Set q(k) = x` SHALL run the Property Set of the object's default member, however `q` is reached.
The rule is measured in [an index that goes to what a member holds](../../../docs/vb6-fidelity-oracle/an-index-that-goes-to-what-a-member-holds.md).
Late-bound reads and Lets don't all follow it yet (#8230).

#### Scenario: A class with a Collection
- **GIVEN** a class with `Public Children As Collection`, and `h` declared as the class
- **WHEN** the program reads `h.Children(1)` or `h.Children("key")`
- **THEN** it gets the Collection's item, and 9 where there is none

#### Scenario: An object put into a collection class
- **GIVEN** a class whose default member has a Property Set that takes an index
- **WHEN** the program runs `Set b(k) = x`, `Set h.Held(k) = x`, `Set t.b(k) = x`, `Set bags(0)(k) = x` or `Set MakeBag()(k) = x`
- **THEN** that Property Set runs with the index and the object

#### Scenario: A store into an array that an object holds
- **GIVEN** `Public List As Variant` in a class, holding an array of three
- **WHEN** the program runs `h.List(1) = 5` or `Erase h.List`
- **THEN** nothing is raised and the array is as it was, and `h.List(9) = 5` raises 9

#### Scenario: A default member without a Set
- **WHEN** `Set q(k) = x` reaches an object whose default member has no Property Set, or an object without a default member
- **THEN** the first raises 450 late-bound and gives the compile error "Type mismatch" early-bound, and the second raises 438

### Requirement: A name behind its module's name or the project's

A name with its standard module's name in front, the project's, or both SHALL do what it does bare, in every statement and expression: a read with
any number of indexes, a Let of the whole or of an element, `Set`, `ReDim`, `Erase`, `Len`, a call and a property. The project's name alone SHALL
find only what every module can see, never a local or a `Private`, and SHALL be refused as ambiguous where two modules have such a name, in a
module's declarations as well.
The rule is measured in [members qualified by the project's
name](../../../docs/vb6-fidelity-oracle/members-qualified-by-the-projects-name.md#a-modules-or-the-projects-name-in-front-of-a-name-2026-12-26-9007-make-native-and-p-code-sp6).

#### Scenario: A second index on another module's variable
- **GIVEN** Module2's `Public Table As Variant`, holding `Array(1, Array(2, 3))`
- **WHEN** the program reads `Module2.Table(1)(0)`, `Project1.Table(1)(0)` or `Project1.Module2.Table(1)(0)`
- **THEN** each is 2

#### Scenario: An object stored in another module's array
- **WHEN** the program runs `Set Module2.Items(1) = obj` with `Public Items(3) As Object` in Module2
- **THEN** the element holds the object, and an index outside the array raises 9

#### Scenario: Inside a Function with the variable's name
- **GIVEN** Module2's `Public Price As Object`, holding an object with a default Property Let, and a Function `Price` in Module1
- **WHEN** `Module2.Price = 5` runs in that Function
- **THEN** the object's default member takes the 5, and the variable still holds the object

#### Scenario: A constant with the name of a Private one
- **GIVEN** Module1's `Private Const M = 1`, and Module2's `Public Const M = 3`
- **WHEN** Module1 declares `Const C = Project1.M`
- **THEN** `C` is 3

#### Scenario: A local with the name of a Public variable
- **GIVEN** a procedure with a local `n`, and Module2's `Public n`
- **WHEN** it reads or stores in `Project1.n`
- **THEN** Module2's variable is meant, and the local keeps its value

### Requirement: An index on a variable that holds no object

A read or a write that names a declared variable and gives it arguments, where it holds neither an array nor an object, SHALL raise a run-time error that
`On Error` traps: 91 where it holds Nothing, and 13 where it holds any other value, Empty, Null and a missing argument included. The
arguments, and the value a write stores, SHALL be evaluated first. A variable named through its module, as `Module1.v(1)`, SHALL do the
same (#8206).
The rule is measured in [an index on a variable that holds no object](../../../docs/vb6-fidelity-oracle/an-index-on-a-variable-that-holds-no-object.md).

#### Scenario: A recordset that never opened
- **GIVEN** `Dim rs As Object`, holding Nothing, under `On Error Resume Next`
- **WHEN** the program runs `x = rs("Name")` or `rs("Name") = 5`
- **THEN** `Err.Number` is 91 and the next statement runs

#### Scenario: A Variant that holds a value
- **WHEN** the program indexes a Variant holding Empty, Null, a number or a String
- **THEN** 13 is raised

#### Scenario: A local shares a procedure's name
- **GIVEN** a local `Hex` or `Twice`, declared As Object, beside VBA's `Hex` or a project Function `Twice`
- **WHEN** the program runs `x = Hex(255)` or `x = Twice(2)`
- **THEN** the local claims the name and 91 is raised

#### Scenario: A name that stays as it was
- **WHEN** a Function gives arguments to its own name, a variable declared with a scalar type is indexed, or a name nothing assigned is
- **THEN** the Function is called, the compile error "Expected array" is given, and the compile error "Sub or Function not defined" is given

### Requirement: An omitted object argument is Nothing

An optional parameter declared As Object, As Form, As Control or As Collection, as a class or form of the project's, or as another object
type of a library's, such as `As TextBox`, SHALL hold Nothing when the caller leaves it out, and `IsMissing` of it SHALL be False. It SHALL
then behave as any object variable holding Nothing does: it can be Set, passed on and tested.
The rows are measured in [an omitted argument declared as an object type](../../../docs/vb6-fidelity-oracle/ismissing-and-the-shape-of-an-omitted-argument.md#an-omitted-argument-declared-as-an-object-type-2026-12-23-8198-make-native-and-p-code-sp6).

#### Scenario: A parent that wasn't given
- **GIVEN** `Sub Init(Optional ByVal Parent As Form)`, called as `Init`
- **WHEN** it runs `Set mParent = Parent`
- **THEN** no error is raised, and `mParent Is Nothing` is True

#### Scenario: A class that shares a library's name
- **GIVEN** a project with a class called `VbMsgBoxResult`
- **WHEN** an omitted parameter is declared `As VbMsgBoxResult`, and another `As VBA.VbMsgBoxResult`
- **THEN** the first is Nothing, and the second isn't an object

#### Scenario: A Variant left out
- **WHEN** an Optional parameter with no type, or declared As Variant, is left out
- **THEN** `IsMissing` of it is True

### Requirement: An argument left out is an Error value

An Optional Variant without a default that the caller leaves out SHALL hold an Error value of number 448, and SHALL do what an Error value
does wherever a program uses it. `IsMissing` SHALL be True of it and of every copy of it. It SHALL equal itself and another one left out, and
SHALL NOT equal `CVErr(448)`. A blank position in a ParamArray SHALL be one too. The rows are measured in [an argument left
out](../../../docs/vb6-fidelity-oracle/an-argument-left-out-is-an-error-value.md) (#7995).

Handed on to one of VB6's own functions, it SHALL count as not written in the arguments that the function declares as a Variant, such as
`Mid`'s length, `Split`'s delimiter, a MsgBox's title and `IRR`'s guess, and SHALL raise error 13 in every other. An optional argument of an
intrinsic control's or a form's method SHALL count as not written where VB6 was measured to do so, `Move` among them, and one of `Move` or
`ZOrder` of a control of another library SHALL raise error 13. A property of a control SHALL raise error 13 for it.

A parameter declared as an object type SHALL be Nothing when it's left out. Where HexIDE can't read the type's library it can't tell a class from an Enum: a
name that ends in `Enum` or `Constants` SHALL be a Long 0, and any other SHALL be Nothing for `Is` and `Set`, stand for Empty where a value is wanted, and
take a value.

#### Scenario: A forgotten IsMissing check
- **GIVEN** `Sub Greet(Optional name)`, called as `Greet`
- **WHEN** it runs `MsgBox "Hello " & name`
- **THEN** it raises error 13 and shows no box
- **AND** `Len(name)`, `name = ""`, `Trim(name)` and `MsgBox name` raise 13 as well

#### Scenario: Its text and its number
- **WHEN** an argument left out is given to `CStr`, `Print #` or `Write #`
- **THEN** they give `Error 448`, `Error 448` and `#ERROR 448#`
- **AND** `CLng` gives 448, `CByte` raises error 6 and `CBool` gives True

#### Scenario: Handed on to a function
- **WHEN** a program calls `Mid("abc", 2, v)` and `Left("abc", v)` with `v` left out
- **THEN** the first is "bc", and the second raises error 13

#### Scenario: Deleting settings
- **WHEN** a program calls `DeleteSetting "app", v` with `v` left out
- **THEN** every section of the program is deleted, as in VB6
- **AND** with `DeleteSetting "app", "s1", v` only the section `s1`

#### Scenario: Stored in a PropertyBag
- **WHEN** a program writes one with `WriteProperty "a", v` and reads it back
- **THEN** `IsMissing` of what it reads is True

#### Scenario: Handed on in an event
- **WHEN** a class runs `RaiseEvent E(v)` with `v` left out
- **THEN** a handler's Variant parameter is still left out
- **AND** with a parameter `ByVal x As Long` the RaiseEvent raises error 13 and the handler doesn't run

### Requirement: Forwarding a missing Variant

A procedure call SHALL use an Optional parameter's default only when its argument position is blank or
absent. A supplied Missing Variant SHALL reach a Variant parameter intact, with ordinary ByRef semantics.
The measured scalar parameters SHALL raise error 13 and the measured object parameters SHALL raise error
424 when given Missing. [VB6 SP6 measurements, native and p-code](https://github.com/hexide-io/HexIDE/issues/8186).

#### Scenario: Passing the missing value on
- **WHEN** an omitted Optional Variant is passed to a required Variant, an Optional Variant with a default, or a Property Let value parameter declared as Variant
- **THEN** `IsMissing` is True and `TypeName` is "Error" in the receiving procedure
- **AND** a write of 3 through a ByRef parameter replaces the caller's Missing with 3

#### Scenario: An optional index on a default member
- **WHEN** a default member's argument position is blank or absent, including on an object returned by a call
- **THEN** the index takes its declared default
- **AND** supplying a Missing Variant in the same position passes it through to a Variant index

#### Scenario: A Collection receives Missing
- **WHEN** Collection Add receives Missing as its item
- **THEN** the item is added and `IsMissing` of the item is True
- **AND** Missing as the index of Item, the default member or Remove raises error 5

#### Scenario: Keeping a choice or array element
- **WHEN** IIf, Choose or Switch selects a supplied Missing Variant, or Array receives one as an element
- **THEN** the choice or element is Missing

### Requirement: Parameterized source-class default members

The interpreter SHALL route arguments on a source-class instance to its default Function/Get on a read
or Property Let on a write, preserving the returned value without scalar coercion (#4606).

#### Scenario: Measured receivers
- **WHEN** arguments reach an instance in a local/module variable, class field, Variant/Object slot, indexed result or parameterless project-class-returning procedure
- **THEN** the default member receives them
- **AND** a typed class variable holding Nothing raises runtime error 91 on indexed reads and writes
- **AND** the results match [#4606](https://github.com/hexide-io/HexIDE/issues/4606) and `docs/vb6-fidelity-oracle/with-new-default-instances-and-set-through-members.md`

#### Scenario: Indexing a parameterless Get's result
- **WHEN** Holder.State is a parameterless Get returning a Bag with default Item(key)
- **THEN** `h.State("k")` reads Item("k") and `h.State("k") = "w"` runs its Property Let

#### Scenario: Arguments on a missing default
- **WHEN** arguments reach a class without a default member
- **THEN** reads and writes raise 438, following the native and p-code measurements in [#4747](https://github.com/hexide-io/HexIDE/issues/4747)

#### Scenario: Arguments on a Sub default
- **WHEN** arguments reach a default Sub on a read or write
- **THEN** an early-bound reference gives the compile error "Expected Function or variable"
- **AND** a late-bound reference runs the Sub on a read, returning Empty; on a write, As Object runs it and raises 451, and a Variant raises 450 without running it

#### Scenario: Arguments on a variable default
- **WHEN** arguments reach a default variable
- **THEN** a late-bound reference raises 451; early-bound Variant arrays return the indexed element, and writes check the index without changing the field
- **AND** early-bound Variant scalar/Empty fields raise 13, array indexes past the bounds raise 9, and typed scalar fields give "Wrong number of arguments or invalid property assignment" on a read or "Can't assign to read-only property" on a write
- **AND** these results follow the native and p-code measurements in [#4747](https://github.com/hexide-io/HexIDE/issues/4747)

#### Scenario: Assignment without a default Let
- **WHEN** an indexed assignment reaches a default Get without a Let, or a default Function
- **THEN** the member runs with the index arguments and a scalar result raises 424 early-bound or 451 late-bound
- **AND** held in a Variant, a write through a default Function raises 450 without running it
- **AND** an object result receives the value through its own default Property Let, as measured in [#4906](https://github.com/hexide-io/HexIDE/issues/4906)

#### Scenario: A default Property without an accessor
- **WHEN** a Let reaches a default Property with no Get and no Let, or a read reaches one with no Get
- **THEN** an early-bound reference gives the compile error "Invalid use of property"
- **AND** a late-bound reference raises 450 without running anything

#### Scenario: A Let of Nothing
- **WHEN** a Let's value is Nothing
- **THEN** it raises 91, following [#5083](https://github.com/hexide-io/HexIDE/issues/5083)
- **AND** a project class's indexed default-member result leaves a Variant target Empty on failure,
  whereas a variable holding Nothing preserves its target

### Requirement: Trailing argument and declared array type refusals

The interpreter SHALL raise `VBCompileErrorException` with "Syntax error" when executing a call
with a trailing omitted argument. A plain `ReDim ... As T` SHALL refuse a changed declared array
element type with "Can't change data types of array elements". These refusals follow the
[VB6 SP6 native and p-code measurements in #2938](https://github.com/hexide-io/HexIDE/issues/2938).

#### Scenario: Trailing comma in a user procedure call
- **WHEN** execution reaches `Show 1,`, `Call Show(1, )` or `x = F(1, )` with an optional second parameter
- **THEN** it raises "Syntax error"
- **AND** `Show 1` without a comma still supplies the declared default, and an interior omission keeps its slot

#### Scenario: Declared Variant array versus scalar Variant
- **WHEN** execution reaches `ReDim Arr(10) As String` after a module-level or local `Dim Arr()`
- **THEN** it raises "Can't change data types of array elements"
- **AND** the scalar Variant control `Dim Arr` still accepts the ReDim and stores "Hello" in a `String()`

### Requirement: ReDim and Erase of a name that isn't an array

ReDim or Erase of a name declared as anything but an array or a Variant SHALL raise "Expected array" as the statement runs,
before the variable is changed. Reached through an untyped parameter, or on a Variant that holds no array, Erase SHALL raise
13, and so SHALL ReDim through an untyped parameter that stands for such a variable, whose value the caller keeps. These are
[measured in VB6 SP6](../../../docs/vb6-fidelity-oracle/redim-and-erase-of-what-isnt-an-array.md).

#### Scenario: ReDim of a Long
- **GIVEN** `Dim n As Long` holding 5
- **WHEN** execution reaches `ReDim n(3)`, `ReDim n(3) As Long` or `ReDim Preserve n(3)`
- **THEN** it raises "Expected array" and stores nothing

#### Scenario: ReDim through an untyped parameter
- **GIVEN** `Sub P(a)` called with a Long variable holding 5
- **WHEN** the procedure executes `ReDim a(3)`
- **THEN** it raises 13, which the procedure can trap, and the caller's variable is still 5
- **AND** with a Variant variable, or the value alone, it makes a Variant array

#### Scenario: ReDim of a Variant
- **GIVEN** a Variant holding a number, a Date or an object
- **WHEN** execution reaches `ReDim v(3)`
- **THEN** v holds a Variant array with upper bound 3

### Requirement: ReDim Preserve may move the lower bound of a Variant's array

ReDim Preserve SHALL change the last dimension's bounds only. Where the name in the statement is a Variant, a parameter or a Type's field included, it SHALL accept a new
lower bound, and the elements SHALL keep their order from the new one on. On an array declared as one it SHALL raise 9 for that and leave the array as it was. These are
[measured in VB6 SP6](../../../docs/vb6-fidelity-oracle/redim-preserve.md#an-array-that-a-variant-holds-may-move-its-lower-bound-2026-12-26-8796-make-native-and-p-code-sp6).

#### Scenario: A Variant's array from 1
- **GIVEN** a Variant v that holds an array from 1 to 3
- **WHEN** execution reaches `ReDim Preserve v(5)`
- **THEN** v goes from 0 to 5, its first three elements are the old ones in their order, and the rest are new

#### Scenario: A Type's Variant
- **GIVEN** a Type with `V As Variant`, and `u.V` holding a Long array from 1 to 3
- **WHEN** execution reaches `ReDim Preserve u.V(1 To 4) As String` and then `ReDim u.V(1 To 4) As String`
- **THEN** the first raises 13 and leaves the array, and the second makes a String array, as for a variable

#### Scenario: A declared array from 1
- **GIVEN** `Dim d() As Long`, dimensioned 1 to 3
- **WHEN** execution reaches `ReDim Preserve d(5)`
- **THEN** it raises 9, and d is unchanged

### Requirement: ReDim declaring a procedure-local array

A plain ReDim of a name not found during procedure execution SHALL declare a dynamic array in that
procedure's environment, including under Option Explicit. The element type SHALL follow the As clause or type character,
or otherwise `PrePass.DefaultTypeOf`, defaulting to Variant. ReDim Preserve of an undeclared name SHALL
raise "Variable not defined" during execution. These behaviours are
[measured in #1495](https://github.com/hexide-io/HexIDE/issues/1495).

#### Scenario: A new array and its later resize
- **WHEN** a procedure executes `ReDim q(2)` with no earlier declaration
- **THEN** q is a local Variant array with upper bound 2
- **AND** a later `ReDim q(5)` clears it and `ReDim q(3) As Long` refuses a change of element type

#### Scenario: An existing module array
- **WHEN** a procedure executes ReDim on its module's `Dim mArr() As Long`
- **THEN** it resizes that module array instead of declaring a local

#### Scenario: ReDim As an enum
- **WHEN** a procedure executes `ReDim a(2) As MyEnum` for a new local or after `Dim a() As MyEnum`
- **THEN** the array SHALL hold Long elements, as measured in [#6400](https://github.com/hexide-io/HexIDE/issues/6400) (`redim-with-an-enum-type.md`)

#### Scenario: ReDim As changes an enum declaration
- **WHEN** an `As` clause changes a declared array's element type between an enum and Long or between distinct enum types
- **THEN** it SHALL raise "Can't change data types of array elements", as measured in [#6400](https://github.com/hexide-io/HexIDE/issues/6400) (`redim-with-an-enum-type.md`)

### Requirement: Allocation limits for new arrays

Before allocating an array, for `ReDim`, `ReDim Preserve`, `Get` or anything else, the interpreter SHALL
raise error 7 when its elements at VB6's sizes would exceed 2,147,483,647 bytes. It SHALL also raise 7
when the array's estimated managed size would exceed half of the memory the GC reports available.

#### Scenario: An array past VB6's limit

- **WHEN** a program runs `ReDim a(1 To 600000000) As Long`, 2.4 GB of Longs
- **THEN** it SHALL raise 7 without allocating the array

#### Scenario: An array past the host's budget

- **WHEN** a new array's estimated managed size is over half of the memory the GC reports available
- **THEN** it SHALL raise 7 without allocating the array

#### Scenario: ReDim Preserve past a limit

- **WHEN** `ReDim Preserve` would grow an array past either limit
- **THEN** it SHALL raise 7 and leave the array's bounds and elements as they were

The first limit is reasoned from a 32-bit process's address space. The second is the host's: on a small
machine it can refuse an array vb6.exe might hold. The managed estimate samples one element of a Type or
fixed-length String array. Those element sizes are still excluded from VB6's 2,147,483,647-byte limit.
The reasoning, and the `Get` measurements, are in
[#7047](https://github.com/hexide-io/HexIDE/issues/7047).

### Requirement: A Random Get keeps the bounds a short record gave

When a Random file's record gives an unlocked dynamic array its bounds and then runs out before its
elements, `Get` SHALL raise 59 with the new bounds installed. A locked array SHALL still raise 10 after
the record is read, and keep its bounds.

#### Scenario: A Long array's record runs out

- **WHEN** a Random record holds only the descriptor of a 1,000-element Long array, and `Get` reads it
- **THEN** `Get` SHALL raise 59 and `UBound` SHALL read 999
- **AND** `Seek` SHALL stay where it was

#### Scenario: A Binary Get reads past the end of the file

- **WHEN** a Binary `Get` into a Variant reads a 1,000-element Long array from a file holding only its 12-byte header
- **THEN** the elements past the end SHALL read 0, and `Seek` SHALL count the whole array as read

vb6.exe raised 59 with the bounds installed for a Long array in
[#7047](https://github.com/hexide-io/HexIDE/issues/7047), and for a Type array in #4925. Other element
types are reasoned from those two.

### Requirement: A name after `!` SHALL be looked up where it stands
A name after `!` SHALL be looked up in the value before it, wherever that value is in a chain of members: a form's control by its
name, or a Collection's item by its key. What it finds SHALL be read, assigned to, called and passed as it would be by its own name
([VB6 SP6, #8075](../../../docs/vb6-fidelity-oracle/a-control-reached-through-a-form-and-a-bang.md)).

#### Scenario: A control of a form that an object holds
- **WHEN** `k.F!Command1.Caption` is read or assigned, with `F` a class's `Public F As Form`
- **THEN** it is the button's caption, and the form's own is unchanged

#### Scenario: A name the form has no control for
- **WHEN** `f!Nope` is read or assigned, or the name is one of the form's own properties or variables
- **THEN** it raises 730

### Requirement: Bracketed Collection keys in bang reads

Both grammars SHALL accept the bracketed bang selectors with spaces or a hash reported in
[#7133](https://github.com/hexide-io/HexIDE/issues/7133). The interpreter SHALL pass the text inside
the brackets as the Collection key, as in the [measured Collection lookups](../../../docs/vb6-fidelity-oracle/collection.md#collection-2026-10-22-1471).

#### Scenario: A bracketed key reads from a Collection

- **WHEN** `rs` holds a Collection with items keyed `"Two Words"` and `"Item #"`
- **THEN** `rs![Two Words]` and `rs![Item #]` return the corresponding items
- **AND** `![Two Words]` inside `With rs` returns the item keyed `"Two Words"`

#### Scenario: A bang key contains a hyphen or dot

- **WHEN** a Collection holds items keyed `"a-b"` and `"a.b"`
- **THEN** both grammars SHALL accept `c![a-b]` and `c![a.b]` and their leading-bang equivalents inside `With c`
- **AND** the interpreter SHALL use the complete text inside the brackets as the key

[Oracle measurements (#7206)](https://github.com/hexide-io/HexIDE/pull/7206)

#### Scenario: A bang key contains punctuation

- **WHEN** a Collection key contains an apostrophe, double quote, question mark, backtick, vertical bar or tilde
- **THEN** both grammars SHALL accept the bracketed bang lookup, including a leading bang inside `With`
- **AND** the interpreter SHALL use the text between the brackets as the key

#### Scenario: A bang key contains an opening bracket

- **WHEN** a bracketed bang key contains an opening bracket within its text
- **THEN** the interpreter SHALL raise “Syntax error” and the language server SHALL report a syntax diagnostic

[Oracle measurements (#7224)](https://github.com/hexide-io/HexIDE/pull/7224)

#### Scenario: The first closing bracket ends a bang key

- **WHEN** source contains `c![a"]"b]` or `c![a]b]`
- **THEN** the interpreter SHALL raise “Syntax error” and the language server SHALL report a syntax diagnostic on that line

[Oracle measurements (#7682)](https://github.com/hexide-io/HexIDE/pull/7682)

### Requirement: Tabs in VB6 source values

The interpreter SHALL expand source tabs in string literals, including conditional compilation literals
and the `Lib` and `Alias` strings in a `Declare`, and in bracketed bang keys. Each tab advances to
the next eight-column stop on its physical line, counting earlier tabs on that line. This SHALL preserve
the source text and token positions. [Oracle measurements (#7716)](https://github.com/hexide-io/HexIDE/pull/7716)

#### Scenario: A source tab contributes spaces to a value

- **WHEN** a literal or bracketed key holds a tab at the physical line's thirteenth character
  and all preceding characters on the line are single-byte characters other than tabs
- **THEN** the tab SHALL contribute four spaces to the value
- **AND** `vbTab` and `Chr$(9)` SHALL still produce a tab at run time

#### Scenario: A source tab follows a multibyte character

- **WHEN** a tab in a source value follows a character on the same line that encodes to multiple bytes in the program's ANSI code page
- **THEN** the interpreter SHALL refuse the value as not implemented under [#7687](https://github.com/hexide-io/HexIDE/issues/7687)

### Requirement: Collection class enumeration

The interpreter SHALL collect a Function or Property Get marked `VB_UserMemId = -4` and call it
when For Each walks a user class held through its own type, Object or Variant. A returned Collection
enumerator SHALL use the existing live Collection cursor.
The successful walks were measured in [#4679](https://github.com/hexide-io/HexIDE/issues/4679).
When the class has no -4 member, the loop header SHALL raise 438. When the -4 member returns
Nothing or the Collection itself, the loop header SHALL raise 451. Under Resume Next the body SHALL
run once and `Next` SHALL raise 92. These errors were measured in
[oracle PR #5976](https://github.com/hexide-io/HexIDE/pull/5976).

#### Scenario: Appending during class enumeration

- **WHEN** a class returns its Collection's `[_NewEnum]` from a -4 member and appends an item during the loop
- **THEN** the loop visits that item after the existing items

#### Scenario: A function declared as the class

- **WHEN** For Each walks the result of a function or property declared as such a class (#9063)
- **THEN** the loop visits its items, as it does for a variable of that class

### Requirement: Opaque Collection enumerator

`Collection.[_NewEnum]` SHALL return a fresh opaque value with TypeName "Unknown", VarType 13 and
IsObject False. Set into IUnknown or Variant SHALL succeed; Set into Object and Let into Variant
SHALL raise 13, following the measured p-code row in #4679. A late call SHALL raise 424.
For Each over an enumerator held as IUnknown SHALL raise 13 at the loop header. Under Resume Next
the body SHALL run once and `Next` SHALL raise 92, as measured in
[oracle PR #5976](https://github.com/hexide-io/HexIDE/pull/5976).

#### Scenario: Independent reads

- **WHEN** two reads of a Collection's `[_NewEnum]` are compared with Is
- **THEN** the result is False

### Requirement: For Each collection references and declarations

The interpreter SHALL parse a For Each collection as a reference, refusing parenthesised expressions,
number/string literals, the bare keywords Nothing, True, False, Null and Empty, New expressions and operators as syntax errors (#3213, measured in
[the issue](https://github.com/hexide-io/HexIDE/issues/3213) and [PR #3215](https://github.com/hexide-io/HexIDE/pull/3215)).
When execution finds a known declared scalar collection, it SHALL raise a compile refusal with
"For Each may only iterate over a collection object or an array". This check occurs on execution,
so it does not diagnose a never-taken path. A late-bound member SHALL count as Variant when a
raised collection under Resume Next determines whether to empty the loop element.

#### Scenario: Typed array element is not a collection
- **WHEN** execution reaches `For Each x In Items(Boom())` with `Dim Items(1) As Long`
- **THEN** it refuses with "For Each may only iterate over a collection object or an array"
- **AND** it does not evaluate Boom

#### Scenario: Late-bound array Function raises under Resume Next
- **WHEN** `o.Items()` through untyped `Dim o` raises and Items is declared As Long()
- **THEN** the failed loop runs its body once and Next empties the loop element and raises 92


### Requirement: Read-only project resources

The interpreter SHALL load the project's `ResFile32` file read-only when configured for a run,
resolving its Windows-format path against the folder its line was read in: the project's, or for a project
since saved in another folder, the one it was opened from (#8564). Its resource reader SHALL support
ordinal and case-insensitive string type/name identifiers, DWORD-aligned headers and payloads,
raw resource bytes and sixteen-slot counted UTF-16 string blocks. Missing, unreadable or malformed
files SHALL supply no lookup results. Language selection SHALL follow the resource intrinsic
lookup rules below; ambiguous unmatched languages SHALL refuse as not implemented (#2626).

#### Scenario: A run reads the project's resource file

- **WHEN** a saved project names `ResFile32="res\probe.res"`
- **THEN** configuring the interpreter reads that file relative to the project folder
- **AND** the run retains its own resource snapshot without keeping the file open

#### Scenario: A string slot is empty

- **WHEN** the counted string for an ID has length zero
- **THEN** the reader reports no string for that ID

#### Scenario: A project is saved in another folder

- **WHEN** a project naming `ResFile32="res\probe.res"` is saved in another folder and run without being reopened
- **THEN** the run reads the file its line named before

### Requirement: A made program holds its project's resource file

HexIDE's own Make SHALL put the resource file a run would read into the program's archive, and the program SHALL read that
copy (#8564). When the project names a resource file that is missing, can't be read, or isn't one it may read, Make
SHALL stop and say so before it writes the program or its archive. The archive's project file SHALL hold only what the
program reads of the project's own.

#### Scenario: A made program is copied to another computer

- **WHEN** a program made from a project naming `ResFile32="res\probe.res"` runs where the project isn't
- **THEN** `LoadResString`, `LoadResPicture` and `LoadResData` answer as they did in the IDE

#### Scenario: The resource file is missing

- **WHEN** the file that `ResFile32` names has gone and the project is made again
- **THEN** Make says that the resource file couldn't be read
- **AND** the program made before, and its archive, are unchanged

### Requirement: A Set reaches a control's property through its form

`Set` of a control's object property SHALL do what it does by the control's own name when the control is reached through more than
one member: `Me`, a form's name or variable, `Forms(n)`, `Controls("name")`, `Parent`, or an element of a control array. Everything
before the last member SHALL be read once, before the property is set. A property that isn't implemented by the control's own name
SHALL be answered the same way through its form. `Set` of a control's `Container` SHALL refuse as not implemented
([#7857](https://github.com/hexide-io/HexIDE/issues/7857)).

#### Scenario: A module gives a form's control a font
- **WHEN** a standard module runs `Set Form1.Label1.Font = Form1.Text1.Font`
- **THEN** the label draws in that font
- **AND** a later change to `Form1.Text1.Font` shows on both controls

#### Scenario: An element of a control array
- **WHEN** code runs `Set Form1.Label1(NextIndex()).Font = f`
- **THEN** `NextIndex` runs once

### Requirement: LoadPicture recognises measured file content and errors

`LoadPicture` SHALL load BMP, ICO, JPEG and GIF content, independent of extension, following the
[#4597 measurements](https://github.com/hexide-io/HexIDE/issues/4597). JPEG and GIF SHALL return Picture
objects with Integer Type 1; the measured 20×10 images SHALL report Long Width 529 and Height 265 HiMetric.
PNG, empty files and unknown content SHALL raise trappable 481, `Invalid picture`.
Missing files in existing folders SHALL raise 53, missing folders 76 and directory paths 75, with descriptions
`File not found: '<path>'`, `Path not found: '<path>'` and `Path/File access error: '<path>'` respectively.
The description SHALL preserve the passed path; relative-path spelling remains unmeasured.
Recognised but undecodable images and other I/O failures
SHALL retain their not-implemented refusals. `LoadPicture` SHALL return an empty Picture, with no error, for every
[measured way of naming no file](../../../docs/vb6-fidelity-oracle/loadpicture-file-kinds-and-file-errors.md#every-way-of-naming-no-file-2026-12-23-7942-sp6):
no arguments, an omitted or empty first one, `vbNullString` and an unassigned String or Variant, whatever follows it. `Null` and
`Nothing` SHALL raise 13. Other argument shapes SHALL refuse as not implemented.
An empty Picture SHALL report Integer Type 0 and Long Width and Height 0, as measured in
[#992](../../../docs/vb6-fidelity-oracle/loadpicture-file-kinds-and-file-errors.md#an-empty-picture-and-what-savepicture-writes-2026-11-21-992-sp6).

For ICO files, `LoadPicture` SHALL take the first 32×32 directory entry when several images exist,
following [#4623](https://github.com/hexide-io/HexIDE/issues/4623) and [the order measurements](https://github.com/hexide-io/HexIDE/pull/4692).
A single-image file SHALL keep its own dimensions. When no entry is 32×32, `LoadPicture` SHALL take
the first image at its own dimensions, following [#4748](https://github.com/hexide-io/HexIDE/issues/4748)
and [the measurements in PR #4837](https://github.com/hexide-io/HexIDE/pull/4837). A selected PNG image or
a BITMAPINFOHEADER image missing its AND mask at any depth SHALL raise trappable 481 regardless of
image-size/resolution header fields. Only the selected image SHALL undergo these checks.
Saved pictures other than a form's `MouseIcon`, SSTab pictures and resource groups SHALL retain their
existing decoding paths.

For CUR files, `LoadPicture` SHALL take the first 32×32 directory entry, or the first entry when none is
32×32. It SHALL return a Type 3 icon picture at the selected image's dimensions, following
[the VB6 SP6 measurements in PR #6524](https://github.com/hexide-io/HexIDE/pull/6524).
An uncompressed 1-, 4-, 8-, 24- or 32-bit cursor DIB SHALL be converted to monochrome with its AND mask.
The white value SHALL be the first palette index nearest white for indexed depths, exactly RGB white for
24-bit, and RGB white with a zero fourth byte for 32-bit. PNG cursor images and cursor pictures in saved
records other than a form's `MouseIcon` SHALL refuse as not implemented (#6525).
Cursor pixels with AND 1 and monochrome XOR 1 SHALL survive loading and saving. The picture SHALL remain
usable as a variable or a form's `MouseIcon`, including when read from its saved record. An assignment that
would draw the cursor SHALL refuse as not implemented before replacing the existing picture.
Drawing the inverting pixels of cursors and icons is tracked by [#6662](https://github.com/hexide-io/HexIDE/issues/6662).
A selected 1-bit XOR bitmap or AND mask cut short SHALL raise trappable 50003, “Unexpected error”.
[VB6 SP6 measurements in PR #6642](https://github.com/hexide-io/HexIDE/pull/6642).
An animated cursor file SHALL raise trappable 481.

For metafiles, `LoadPicture` SHALL retain the file bytes and expose the Integer Type and Long HiMetric
Width and Height measured in [PR #6643](https://github.com/hexide-io/HexIDE/pull/6643) for #6526.

#### Scenario: A placeable WMF supplies a bounding box and inch

- **WHEN** a placeable WMF loads
- **THEN** it has Type 2 and each bounding-box extent is converted to whole twips by truncation using the
  header's inch, with inch 0 treated as 1440
- **AND** the twip extents convert to HiMetric with halves rounded away from zero
- **AND** the checksum is ignored
- **AND** a reversed box, two zero-twip dimensions or a WMF without a placeable header raises 481
- **AND** a box with just one zero-twip dimension refuses as not implemented (#6526)

#### Scenario: An EMF supplies a frame

- **WHEN** an EMF in the measured header layout loads
- **THEN** it has Type 4 and its dimensions are the right minus the left and the bottom minus the top,
  including zero and negative results

#### Scenario: A program assigns a metafile to a picture property

- **WHEN** the target is a PictureBox's DragIcon or a form's Icon or MouseIcon
- **THEN** it raises 380 and preserves the previous picture
- **WHEN** the target is a PictureBox's, Image's or form's Picture
- **THEN** it refuses to draw the metafile before replacing the previous picture (#6526)

A form's saved `MouseIcon` SHALL read an ICO or CUR held whole in a length-prefixed StdPicture record
using the `LoadPicture` decoding path (#6489, [VB6 SP6 measurements in PR #6524](https://github.com/hexide-io/HexIDE/pull/6524)).
The form SHALL keep the returned icon picture for subsequent reads. A missing record, another record
layout or a non-icon picture SHALL refuse as not implemented (#6489). The cursor refusal SHALL keep #6525.
An MDIForm's saved `MouseIcon`, and an assignment to an MDIForm's `MouseIcon` of anything but a Picture or
`Nothing`, SHALL refuse as not implemented, because VB6 measured those on a form only (#5313).

#### Scenario: A form reads its saved icon before assignment

- **WHEN** a form's saved MouseIcon holds a 32×32 icon in the measured record layout (S1)
- **THEN** MouseIcon reports Type 3 and Width and Height 847 HiMetric
- **AND** `MouseIcon Is MouseIcon` is True

#### Scenario: A form reads its saved 1-bit cursor before assignment

- **WHEN** a form's saved MouseIcon holds a CUR with several 1-bit images including a 32×32 image (S3)
- **THEN** MouseIcon reports Type 3 and Width and Height 847 HiMetric for the selected 32×32 image
- **AND** `MouseIcon Is MouseIcon` is True

#### Scenario: A cursor contains two 1-bit images and neither is 32×32

- **WHEN** LoadPicture reads a CUR with a 64×64 image followed by a 48×48 image
- **THEN** the Picture reports Type 3 and Width and Height 1693 HiMetric

#### Scenario: A 32×32 black-and-white 1-bit cursor draws as its icon twin

- **WHEN** LoadPicture reads a CUR whose selected image is a 32×32 black-and-white 1-bit DIB with opaque or transparent pixels
- **THEN** the picture draws the same pixels as an ICO holding the same image

#### Scenario: A colour cursor draws in a PictureBox

- **WHEN** a program assigns a 4-bit cursor picture with no inverting pixels to an AutoRedraw PictureBox
- **THEN** the selected white palette index draws white and other indexes draw black
- **AND** the AND mask leaves the background visible at transparent pixels

#### Scenario: An inverting cursor can be held and saved

- **WHEN** a program loads C1INV into a Picture variable and assigns it to the form's MouseIcon
- **THEN** the picture reports Type 3 and Width and Height 847 HiMetric
- **AND** MouseIcon holds the same picture, which SavePicture can write including the inverting pixels
- **AND** assigning the picture to a PictureBox refuses before replacing its Picture

#### Scenario: An icon contains a larger PNG beside a 32×32 bitmap

- **WHEN** LoadPicture reads an ICO with a 256×256 PNG and a masked 32×32 bitmap in either order
- **THEN** the Picture reports Type 3 and Width 847 HiMetric
- **AND** it draws the 32×32 bitmap

#### Scenario: A program falls back after a picture error

- **WHEN** a program calls LoadPicture on a PNG or a missing file, folder or directory path
- **THEN** On Error Resume Next exposes the measured Err.Number and Err.Description
- **AND** On Error GoTo reaches its handler so the program can use its fallback

### Requirement: Resource intrinsics read the project snapshot

`LoadResString` SHALL return counted UTF-16 strings and `LoadResData` SHALL return zero-based Byte arrays
from the resource snapshot, following the [#2626 measurements](../../../docs/vb6-fidelity-oracle/loadresstring-loadresdata-and-loadrespicture.md).
Empty strings, absent resources and string tables requested as raw data SHALL raise 326.
`LoadResPicture` SHALL load the measured 24-bit bitmap layout into the shared Picture object, report
326 for absent/wrong-kind resources and 485 for invalid kinds. Per [the later #2626 measurements](https://github.com/hexide-io/HexIDE/issues/2626),
icon/cursor groups SHALL return 32×32 Pictures, Type Integer 3 and Width/Height Long 847 HiMetric;
the measured 2×2 bitmap SHALL return Type Integer 1 and Width/Height Long 53. These property types
SHALL also apply to LoadPicture objects. Per [the icon-size measurements](https://github.com/hexide-io/HexIDE/pull/3969),
a 16/32 resource icon group SHALL select its 32-pixel image; a 16-only group SHALL stretch to 32.
LoadPicture SHALL preserve a 16-only icon at 423 HiMetric and select the 32-pixel image from a
16/32 file at 847 HiMetric. Selection without a 32-pixel image but with a larger one remains unmeasured.
Native/default handles and other bitmap layouts SHALL refuse.
The intrinsics SHALL accept required named parameters id, id/type and id/restype respectively.
Resource lookup SHALL prefer the program locale's exact language, then primary language, then a
sole other language; ambiguous unmatched languages SHALL refuse as not implemented. An empty
string slot in the selected block SHALL raise 326 without trying another language.

#### Scenario: Resource text and data

- **WHEN** a project requests string 102 or raw resource 201 from the measured fixture
- **THEN** the string is `café€` and the raw data is Byte() with bounds 0 to 3 and bytes 1, 2, 3, 250

#### Scenario: Bitmap object

- **WHEN** the program uses Set with `LoadResPicture(301, vbResBitmap)`
- **THEN** it receives the shared picture object whose TypeName is `Picture`
- **AND** native Handle access refuses rather than inventing a handle

#### Scenario: Resource language block selection

- **WHEN** an en-GB program reads string 101 from en-US and de-DE versions of block 7
- **THEN** it receives the en-US value, regardless of resource order
- **AND** an empty en-US slot raises 326 even if de-DE fills it
- **AND** a block available only in de-DE is read

### Requirement: ObjPtr SHALL preserve object identity
`ObjPtr` SHALL return Long identities satisfying the relations measured in
[#2622](https://github.com/hexide-io/HexIDE/issues/2622) (measuring PRs #2624 and #2628).
The additional operand and argument-count rules follow [#7577's SP6 measurements](../../../docs/vb6-fidelity-oracle/objptr-strptr-and-varptr-by-their-relations.md#the-operand-shapes-and-argument-counts-left-2026-12-22-7577-sp6).
These identities need not be native addresses. Unmeasured non-object operand types SHALL be refused
as not implemented.

#### Scenario: Nothing and live object aliases
- **WHEN** `ObjPtr` reads Nothing, an unset Object or an Object set to Nothing
- **THEN** it SHALL return zero as a Long
- **WHEN** two names reference the same live object
- **THEN** their identities SHALL be equal and non-zero
- **AND** a different live object SHALL have a different identity

#### Scenario: Measured invalid operands
- **WHEN** `ObjPtr(5)`, `ObjPtr("a")` or `ObjPtr` of a Byte, Long, Double, Currency, Boolean or Date variable executes
- **THEN** it SHALL raise run-time error 13 for VB6's compile-time Type mismatch

#### Scenario: Variant operands
- **WHEN** a Variant holds Empty, a Long or Null
- **THEN** `ObjPtr` SHALL raise run-time error 424
- **AND** an implicit Variant SHALL read as Empty on its first use
- **WHEN** a Variant holds Nothing or an object
- **THEN** `ObjPtr` SHALL return zero or the identity of that object, respectively

### Requirement: StrPtr and VarPtr SHALL preserve measured identities
`StrPtr` and `VarPtr` SHALL return Long identities satisfying the native/p-code relations in
[issue #2622](https://github.com/hexide-io/HexIDE/issues/2622), measured in PRs #2624 and #2628.
The additional operands follow [#7577's SP6 measurements](../../../docs/vb6-fidelity-oracle/objptr-strptr-and-varptr-by-their-relations.md#the-operand-shapes-and-argument-counts-left-2026-12-22-7577-sp6).
The whole-array and additional `StrPtr` cases follow [oracle PR #7716](https://github.com/hexide-io/HexIDE/pull/7716).
The identities SHALL NOT promise native addresses. Unmeasured conversions and target shapes SHALL
be refused as not implemented.

#### Scenario: String buffers and variable storage
- **WHEN** StrPtr reads vbNullString or an unassigned String
- **THEN** it SHALL return zero
- **WHEN** a String is assigned empty text or copied from another assigned String
- **THEN** its buffer identity SHALL be non-zero and separate from the source buffer
- **AND** repeated reads SHALL preserve its identity
- **WHEN** VarPtr reads variables
- **THEN** each variable SHALL have a stable, distinct, non-zero identity separate from its String buffer
- **AND** local Type identity ranges SHALL be reclaimed at the end of the call
- **AND** each program run SHALL have its own identity allocator

#### Scenario: Array storage and parameter passing
- **WHEN** VarPtr reads adjacent one-dimensional Long, Integer, Currency or Variant elements
- **THEN** their identities SHALL differ by 4, 2, 8 or 16 respectively
- **WHEN** a parameter is passed ByRef
- **THEN** VarPtr and a String parameter's StrPtr SHALL match the caller's identities
- **AND** a ByRef field's VarPtr SHALL still match after a whole-record assignment to its owner
- **WHEN** it is passed ByVal
- **THEN** those identities SHALL differ from the caller's

#### Scenario: Measured temporary operands
- **WHEN** StrPtr(5) or VarPtr(5) executes
- **THEN** it SHALL return a non-zero Long identity
- **WHEN** `VarPtr` reads the measured Integer literal or the sum of a declared Long variable and an Integer literal twice
- **THEN** its identity SHALL be the same in separate statements and the sum's identity SHALL be distinct from the variable's
- **AND** two such sums in one statement SHALL have different identities
- **AND** a Variant parameter SHALL use its own declared view when classifying the sum

#### Scenario: String conversions and Variant buffers
- **WHEN** `StrPtr` reads a measured Long, Double, Boolean, Date or Currency operand, or a Variant holding Empty
- **THEN** it SHALL return a non-zero identity for a converted String
- **AND** an implicit Variant SHALL read as Empty on its first use
- **WHEN** it reads Null or a Variant holding Null
- **THEN** it SHALL raise run-time error 94
- **WHEN** it reads `CVErr(1)`
- **THEN** it SHALL raise run-time error 13
- **WHEN** it reads literal Nothing
- **THEN** it SHALL report VB6's compile error "Invalid use of object" as the statement runs
- **WHEN** it reads a Variant holding a copy of a String
- **THEN** it SHALL return the copy's stable non-zero identity, distinct from the original's
- **WHEN** it reads a `String * 5` variable
- **THEN** it SHALL return a stable non-zero identity

#### Scenario: Additional array layouts
- **WHEN** `VarPtr` reads adjacent one-dimensional Byte, Boolean, Single, Double or Date elements
- **THEN** their identities SHALL differ by 1, 2, 4, 8 or 8, respectively
- **WHEN** it reads String, Object or Collection elements
- **THEN** adjacent elements SHALL be four bytes apart
- **WHEN** it reads local fixed `String * 3` elements
- **THEN** adjacent elements SHALL be eight bytes apart, as p-code measures
- **WHEN** it reads elements of a Type array with a measured layout
- **THEN** the step SHALL be the Type's padded size
- **WHEN** it reads elements of the measured multidimensional Long and Integer arrays
- **THEN** the first subscript SHALL vary fastest
- **WHEN** it reads elements of a ParamArray
- **THEN** adjacent elements SHALL be 16 bytes apart, with identities distinct from the caller's variables

#### Scenario: Fixed-width scalar record members
- **WHEN** `VarPtr` reads the measured record's scalar fields, in declaration order
- **THEN** the offsets SHALL be 0, 4, 8, 12 and 26 from the record's identity
- **AND** `Len` and `LenB` SHALL return 20 and 28 for that record, respectively
- **WHEN** `VarPtr` reads its fixed-string field
- **THEN** it SHALL refuse as unimplemented, since the measurements gave different offsets in native code and p-code

#### Scenario: Measured invalid calls
- **WHEN** any of the three pointer intrinsics receives zero or two positional arguments
- **THEN** it SHALL raise run-time error 449 or 450, respectively
- **WHEN** `VarPtr` receives a whole declared array or `StrPtr` receives a whole dynamic Long array
- **THEN** it SHALL raise run-time error 13
- **WHEN** `VarPtr` receives a Variant holding an array
- **THEN** it SHALL return the Variant's slot identity

### Requirement: ErrObject assignments and creation SHALL match measured VB6 errors

A variable declared `As ErrObject` SHALL accept Err and Nothing. Assigning a Collection SHALL
raise 13 and preserve the previous reference. `New ErrObject` SHALL raise a trappable run-time
-2147221164, "Class not registered" followed by CR LF (22 characters; VB6 SP6 native/p-code/IDE
measurement in [#4676](https://github.com/hexide-io/HexIDE/issues/4676), oracle PR #4731).

#### Scenario: Refused Collection assignment

- **GIVEN** `e As ErrObject` holds Err
- **WHEN** `Set e = New Collection` executes under `On Error Resume Next`
- **THEN** Err.Number is 13 and `e Is Err` remains True

#### Scenario: ErrObject cannot be created

- **GIVEN** `e As ErrObject` holds Nothing
- **WHEN** `Set e = New ErrObject` executes under `On Error Resume Next`
- **THEN** Err.Number is -2147221164, Err.Description is "Class not registered" followed by CR LF (length 22), and e remains Nothing

### Requirement: One engine SHALL serve every execution path
Running from the IDE, running under automation, and running in tests SHALL all execute through the same
interpreter, and there SHALL NOT be a separate simplified engine for any of them.

A demonstration engine that diverges from the tested one is a guarantee that the tests are green about
something nobody ships. Sharing one engine means a passing test is evidence about the thing the developer
actually runs, and a bug found by automation is a bug in the product.

#### Scenario: Running the same program three ways
- **WHEN** the same program is run from the IDE, from automation, and from a test
- **THEN** all three produce the same result, because all three execute the same engine

### Requirement: Execution SHALL walk the parse tree directly
The interpreter SHALL execute by walking the concrete syntax tree and applying runtime semantics, and SHALL
NOT construct a bound semantic model or perform static semantic analysis.

This is a boundary rather than a stage. Producing a bound model — cross-file name resolution, type
inference, semantic diagnostics — is what a real language engine does, and starting one here would grow a
half-built compiler frontend that nobody committed to finishing and that would make the backend seam harder
to hand over rather than easier. Runtime scope and runtime types are execution machinery and are in bounds;
analysing code without running it is not.

#### Scenario: A feature that needs whole-program knowledge
- **WHEN** a proposed feature requires resolving or type-checking code without executing it
- **THEN** it is out of scope for this engine and belongs behind the replaceable backend seam

#### Scenario: An error VB6 reports before running
- **WHEN** a condition VB6 detects when compiling is detected here only as the statement executes
- **THEN** it is reported with the same error number, at run time rather than before it
- **AND** the difference in timing is recorded rather than treated as a defect

### Requirement: Measured compile refusals SHALL stop execution
The interpreter SHALL raise its compile-error exception when execution reaches `Continue Do` or `With Debug`,
with "Syntax error". A scalar assignment through explicit `Me.` to an explicitly Private class field SHALL
raise "Method or data member not found". These refusals are measured on vb6.exe SP6, native and p-code (#2121);
the walk does not check paths it never executes.

#### Scenario: Continue in a post-tested Do loop
- **WHEN** execution reaches `Continue Do` inside `Do ... Loop Until`
- **THEN** execution stops with the compile error "Syntax error"

#### Scenario: Debug used as a With target
- **WHEN** execution reaches `With Debug`
- **THEN** execution stops with the compile error "Syntax error"

#### Scenario: Private field assigned through Me
- **WHEN** a class declares `Private mN As Integer` and its method executes `Me.mN = 5`
- **THEN** execution stops with the compile error "Method or data member not found"
- **AND** `On Error Resume Next` cannot trap that compile error

### Requirement: Cross-module constants SHALL initialise their module on demand
A module-level Const or array bound reading another standard module's Public Const SHALL run that module's
declarations first, once, regardless of project list order or startup entry point. Re-entering a module still
running its declarations SHALL raise "Circular dependencies between modules" as a compile error during execution.
The dependency check SHALL operate per module, including array bounds, and SHALL NOT treat procedure bodies as
module declaration dependencies. Within one module, constant expressions SHALL retain source order.

#### Scenario: A declaration reads a later module's constant
- **WHEN** Module1 declares `Public Const A = Module2.B + 1` and Module2 declares `Public Const B = 2`
- **THEN** A is 3 in either module list order

#### Scenario: A module cycle without a constant cycle
- **WHEN** Module1 declares `Public Const A = 1` and `Public Const C = B + 1`, and Module2 declares `Public Const B = A + 1`
- **THEN** execution refuses the declarations with "Circular dependencies between modules"

### Requirement: Behaviour SHALL be verified against the real product before it is pinned
Where the correct behaviour of a language rule is uncertain, it SHALL be established by running the original
VB6 and observing what it does, and SHALL NOT be settled from documentation or recollection. The verified
result SHALL be recorded so it is not re-derived.

This is not caution for its own sake — checking has repeatedly overturned the obvious answer. A result type,
an overflow boundary, a rounding rule and a coercion have each turned out differently from what the
documentation implied. Pinning a test to a guess is worse than leaving it unpinned, because it makes the
wrong answer permanent and looks like evidence.

#### Scenario: An uncertain semantic rule
- **WHEN** the exact behaviour of an operator, conversion or intrinsic is not certain
- **THEN** it is checked against the original product before a test asserts it

#### Scenario: A verified result
- **WHEN** behaviour has been confirmed against the original product
- **THEN** it is recorded so the next person does not have to repeat the experiment

### Requirement: The engine SHALL reproduce VB6's intended behaviour, including its deliberate quirks
The runtime SHALL implement the semantics VB6 intended rather than the semantics of the host language, and
SHALL reproduce VB6's deliberate behaviour even where it is surprising.

The quirks are the product. A developer who knows that string positions start at one, that rounding goes to
even, that one truncation function floors and the other truncates toward zero, and that a hexadecimal
literal is a two's-complement bit pattern, will read results as correct or incorrect on that basis. An engine
that quietly uses the host language's rules instead is wrong in exactly the places an experienced user
checks first. This does not extend to reproducing VB6's *defects*, which is a separate judgement.

#### Scenario: Rounding a value ending in a half
- **WHEN** a value exactly between two integers is narrowed
- **THEN** it rounds to even, not away from zero

#### Scenario: Indexing a string
- **WHEN** a string position is given
- **THEN** the first character is at position one

#### Scenario: A hexadecimal literal at the top of the range
- **WHEN** a hexadecimal literal fills the width of an integer
- **THEN** it is interpreted as a two's-complement bit pattern rather than a large positive number

#### Scenario: Converting a hex or octal String
- **WHEN** CInt, CLng, CByte, CDbl, CCur, CSng, CDec or Val reads a hex or octal String
- **THEN** width follows the unsigned value, independent of leading zeros
- **AND** CInt and Val read signed 16 bits through &HFFFF; the other conversions retain that unsigned value
- **AND** values from &H10000 through &HFFFFFFFF are read as signed 32 bits before range checking
- **AND** above &HFFFFFFFF CInt, CByte and Val retain low 32 bits, CLng raises 6, and the other conversions read the whole value
- **AND** numeric conversions refuse a trailing `&` with error 13 (the literal form remains valid)

#### Scenario: A For body changes its counter
- **WHEN** a counter of any numeric type, a Date or a Variant in `For i = 1 To 10` is incremented by the body (#7845)
- **THEN** Next reads the variable back and adds the step, giving passes 1, 3, 5, 7, 9 and leaving 11
- **AND** resetting the counter to 0 at 3 in `For i = 1 To 3` repeats 1, 2, 3 until execution exits

#### Scenario: A Variant For counter is its own limit or step
- **WHEN** a Variant counter is also the loop's limit or step, in brackets or not, or is reached as one by another ByRef name (#8420)
- **THEN** the loop's type is settled first, the start is stored next, and the limit and the step are read as numbers last, so `For v = 1 To v` runs once
- **AND** `For v = 1 To v + 0` uses the value from before the loop, as does a counter of any other type

#### Scenario: A For header raises under On Error Resume Next
- **WHEN** a header's start, limit or step raises, and the program carries on into the loop (#8420)
- **THEN** neither the limit nor the step is kept from that run, and Next uses those of the last header that worked, or 0
- **AND** a Variant counter without such a header raises 92 at Next, and holds the start if only text in the limit or the step raised
- **AND** Null in a header raises 94

#### Scenario: A For body leaves a Variant counter holding something else
- **WHEN** the body leaves a Variant counter holding a String, a Boolean, Empty, a Date or a Decimal (#7845)
- **THEN** Next adds the step to the Double the String spells, to -1 or 0 for the Boolean, to 0 for Empty, and to the Date or Decimal
- **AND** Null raises 94, and an object, Nothing, an array, an Error value or text that isn't a number raises 13

#### Scenario: The first day of the week comes from the locale
- **WHEN** a program gives `vbUseSystemDayOfWeek` to `Weekday`, `WeekdayName`, `DatePart("w")`, `DateDiff("ww")` or `Format(d, "w")`,
  or leaves the first day out of `WeekdayName` (#7846)
- **THEN** the week starts on the regional setting's first day, so `WeekdayName(1)` is Monday under en-GB and Sunday under en-US
- **AND** the others start on Sunday when it is left out

#### Scenario: The week of the year
- **WHEN** a program reads `DatePart("ww", d, firstDay, firstWeek)` or `Format(d, "ww", firstDay, firstWeek)` (#7877)
- **THEN** week 1 holds 1 January for `vbFirstJan1`, which is also what leaving it out means
- **AND** it is the first week with four days in the new year for `vbFirstFourDays`, so the last days of December can be in week 1
- **AND** it is the first full week for `vbFirstFullWeek`, and the regional setting's rule for `vbUseSystem`
- **AND** a first day outside 0 to 7, or a first week outside 0 to 3, raises 5

#### Scenario: An argument out of its range
- **WHEN** an argument of `DateSerial` or `TimeSerial` rounds to a value past an Integer (#7846)
- **THEN** the call raises 6
- **AND** `Space` and `String` with a negative count, and `Mid` with a negative length, raise 5 (#7874)
- **AND** `Abs` of a typed Integer's or Long's minimum raises 6, and of a Variant holding it gives the next wider type

### Requirement: The value model SHALL implement VB6's scalar types with their real ranges
The runtime SHALL provide VB6's distinct numeric types with their documented ranges and a working date type,
and SHALL type literals as VB6 types them. It SHALL raise a trappable error when a result or store falls
outside the target type's range, with arithmetic widening where VB6 widens.

Collapsing the numeric types onto one wide type makes most programs appear to work and a few produce
silently different answers — the worst possible failure distribution. Overflow in particular is load-bearing:
a VB6 program can depend on it being raised, and an engine that quietly promotes instead will compute a
different result rather than reporting a problem.

#### Scenario: Arithmetic exceeding the result type
- **WHEN** an arithmetic result falls outside the range of its fixed result type
- **THEN** an overflow error is raised and can be trapped, rather than the value widening

#### Scenario: Storing a value too large for its declared type
- **WHEN** a value outside a declared numeric type's range is assigned to a variable of that type
- **THEN** an overflow error is raised

#### Scenario: A String is stored in a Currency
- **WHEN** a plain decimal String is assigned to a Currency target ([#7985](https://github.com/hexide-io/HexIDE/issues/7985))
- **THEN** the store preserves the decimal digits and rounds to four places, ties to even, as `CCur` does
- **AND** both Currency endpoints can be stored and a value outside the rounded range raises error 6

#### Scenario: Text with the currency symbol
- **WHEN** a String such as `"£12.50"`, `"12.50£"` or `"(£5)"` is converted, stored, compared or used where a number is wanted, and
  the regional settings' currency symbol is `£` ([#8231](https://github.com/hexide-io/HexIDE/issues/8231))
- **THEN** it is read as the number, and `IsNumeric` of it is True
- **AND** another currency's symbol, or the symbol alone, raises error 13
- **AND** the symbol may stand once before the number and any number of times after it, with one sign or a pair of brackets but not
  both, and spaces anywhere round it

#### Scenario: The regional settings give money its own separators
- **WHEN** text is read as a number, and the settings' decimal or thousands separator for money isn't the one for numbers
- **THEN** either pair is read, with a currency symbol or without
- **AND** a character that's in both pairs with two meanings keeps the one it has in a number
- **AND** where the thousands separator is a no-break space, an ordinary space is read as one, and a tab or a line break isn't

#### Scenario: A hexadecimal or octal String is stored in an Integer
- **WHEN** a hexadecimal or octal String within unsigned 16-bit range is assigned to an Integer target ([#7985](https://github.com/hexide-io/HexIDE/issues/7985))
- **THEN** the store reads it as a signed 16-bit Integer, so `"&HFFFF"` and `"&O177777"` both store -1

#### Scenario: Arithmetic at the edge of the Date range
- **WHEN** addition involving a Date held in a Variant, or subtraction of a number from such a Date, produces a finite serial outside the Date range
- **THEN** the interpreter returns the serial as a Double
- **AND** the corresponding typed arithmetic raises error 6. HexIDE also raises error 6 for the typed number-first addition that produces an out-of-range Date in VB6 ([oracle PR #5970](https://github.com/hexide-io/HexIDE/pull/5970)).

#### Scenario: A Variant Double outside the Date range is assigned to a Date
- **WHEN** a Variant holds a finite Double outside the Date range and is assigned to a Date variable
- **THEN** the interpreter raises error 13 ([oracle PR #5970](https://github.com/hexide-io/HexIDE/pull/5970))
- **AND** numeric `CDate` on an out-of-range serial raises error 6 ([CDate measurements](../../../docs/vb6-fidelity-oracle/verified-findings.md#date))

#### Scenario: Typing an unsuffixed literal
- **WHEN** a whole-number literal is written without a type suffix
- **THEN** it takes the narrowest VB6 type that holds it
- **AND** an unsuffixed literal with a decimal point is a double-precision value

### Requirement: Procedure calls SHALL bind parameters as VB6 does
User-defined procedures SHALL be callable, SHALL pass parameters by reference unless declared otherwise, and
SHALL support by-value, optional, named and ParamArray arguments. Each call SHALL keep only its own bindings
(parameters, locals, return name and `Me`), falling back to the module or instance environment before
project-wide names, without copying the module's bindings.

By-reference-by-default is the single most consequential difference between VB6 and the languages most
implementers reach for. A procedure that modifies its parameter is idiomatic VB6, and an engine that passes
by value will run such a program to completion while producing the wrong answer.

#### Scenario: A procedure without a local binding for a module variable
- **WHEN** a procedure reads or writes a module variable it does not shadow
- **THEN** the lookup reaches the module's existing slot through the enclosing environment
- **AND** that binding is not copied into the procedure's own names

#### Scenario: A procedure modifying its parameter
- **WHEN** a procedure assigns to a parameter that was not declared by value
- **THEN** the caller's variable is modified

#### Scenario: A parameter declared by value
- **WHEN** a parameter is declared by value and the procedure assigns to it
- **THEN** the caller's variable is unchanged

#### Scenario: An object parameter given another object, or none
- **WHEN** a parameter declared as a class, an interface, a form, a control, `Collection` or `Object` is given a value it can't hold, by
  value or by reference ([#8229](https://github.com/hexide-io/HexIDE/issues/8229))
- **THEN** an object of another type raises 13, and anything that isn't an object raises 424, or 13 when the call goes through an object
  variable, before the procedure runs
- **AND** `Nothing` is taken, an interface takes an object that implements it, and what was made for the refused call is released
- **AND** a `Set` of an object of another type into the parameter, or into a Function's result, raises 13 inside the procedure and leaves
  what it held, the caller's variable included
- **AND** `Control` also takes `App`, `Screen`, `Clipboard` and `Printer`
- **AND** `p(1) = 5` on a parameter `As Collection` raises 424 and leaves the item as it was ([#7955](https://github.com/hexide-io/HexIDE/issues/7955))

#### Scenario: Wrong arguments through an object variable
- **WHEN** a procedure of the project is called through a Variant, a variable `As Object` or `As Form`, or one `As Control` that holds a
  UserControl, with too many arguments, too few, or a name no parameter has ([#8230](https://github.com/hexide-io/HexIDE/issues/8230))
- **THEN** 450, 449 or 448 is raised as the call runs, after every argument is evaluated in the order written, and `On Error` traps it
- **AND** an index for a member that takes none runs the member and goes to the default member of the object it gives, 451 where it
  gives something else and 438 where it gives Nothing

#### Scenario: A ParamArray parameter
- **WHEN** a procedure declared with a ParamArray is called with arguments after its fixed parameters
- **THEN** the ParamArray is a Variant array from 0 holding those arguments, empty when there are none
- **AND** a store through one of its elements modifies the caller's variable, converted to that variable's type

#### Scenario: An unspaced parenthesised member-call argument
- **WHEN** a member call statement puts its parenthesised argument directly after the member name
- **THEN** it runs as the spaced form does, with the parenthesised expression passed by value

#### Scenario: A module-qualified statement call passes an indexed With member
- **WHEN** `Module2.Foo .Objs(0).Value, 1` appears inside `With x`, as built in the [#5832 probes](../../../docs/vb6-fidelity-oracle/five-constructs-vb6-builds-that-hexides-grammars-refused.md#the-probes)
- **THEN** the interpreter calls `Module2.Foo` with the `Value` of `x.Objs(0)` and `1` as its two arguments

#### Scenario: Single-argument calls and longer indexed With chains
- **WHEN** `Module2.Bar .Objs(0).Value`, `Module2.Bar .Objs(0).Child.X` or `Module2.Foo .Objs(0).Child.X, 1` appears inside `With x`, as measured in [#5866](https://github.com/hexide-io/HexIDE/issues/5866)
- **THEN** the interpreter calls the named procedure in `Module2`, passing the value the whole chain reads from `x.Objs(0)` as its first argument, and `1` as `Foo`'s second
- **AND** a trailing comment or a colon followed by another statement leaves the preceding call's argument intact

#### Scenario: A variable written with its module's name is passed by reference
- **WHEN** `Bump Module2.G`, `Bump Project1.Module2.G` or `Bump Project1.G` passes a standard module's variable, its element or a
  field of its Type to a ByRef parameter that the procedure changes
- **THEN** the variable SHALL hold the changed value afterwards, as it does for `Bump G` (#7920, measured)
- **AND** a form's or a class's Public variable, a Const, a Property Get and an expression SHALL be passed as a copy
- **AND** a name the module doesn't declare SHALL never reach another module's variable, and an ambiguous `Project1.G` SHALL be
  refused as a read of it is
- **AND** a parameter given a field straight in a variable's record SHALL go on being that field when the whole record is replaced

#### Scenario: A qualified statement call passes an indexed With expression
- **WHEN** a statement calls `Module2.Bar` or `Module2.Foo` inside `With x` with a measured argument from [#5866](https://github.com/hexide-io/HexIDE/issues/5866), such as `.Objs(0).Child.Items(1)`, `.Objs(0).Fn(2)`, `.Objs(0).Value + 1` or `.Objs(0).Value = 7`
- **THEN** the interpreter evaluates that expression against the With target and passes the result to the callee
- **AND** `y.Child.M .Objs(0).Value` calls `M` on `y.Child`, passing the value read from `x.Objs(0).Value`

#### Scenario: An unqualified Left expression passes over a parameterless project function

- **GIVEN** a standard module declares `Function Left() As String`
- **WHEN** an unqualified `Left` or `Left$` expression supplies two positional arguments
- **THEN** the call reaches the library, as in `Left("abc", 1)` returning `"a"`
- **AND** reading `Left` without arguments still calls the project function. [SP6 measurements](../../../docs/vb6-fidelity-oracle/a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left.md#other-library-functions-beside-a-parameterless-project-function-of-the-same-name-2026-12-22-7582-sp6)

### Requirement: Measured implicit call statements with a type character

Both grammars SHALL accept the implicit call statements `DoEvents%` and `Chr$ (13) + Chr$(10)` measured in
[oracle PR #7206](https://github.com/hexide-io/HexIDE/pull/7206). The interpreter SHALL discard the function result.
The interpreter SHALL run a user Sub or Function called by a suffixed name without testing the character
against its declared type. A user procedure SHALL take precedence over an intrinsic with the same name.
Implemented intrinsics SHALL run and discard their results. A suffixed Mid or Len statement, or an intrinsic
with a single parenthesised argument group containing a comma, SHALL raise “Syntax error”.

A Property, Declare or other global member called with a character, a `Date$` or `Time$` statement, and a
user procedure with a single parenthesised argument group containing a comma SHALL raise the not-implemented
error naming #7209. [Oracle measurements (#7224)](https://github.com/hexide-io/HexIDE/pull/7224)

#### Scenario: A DoEvents statement carries an Integer character

- **WHEN** the measured program executes `DoEvents%`
- **THEN** it calls DoEvents and Err.Number reads 0

#### Scenario: A Chr$ statement takes a parenthesised expression followed by an operator

- **WHEN** execution reaches `Chr$ (13) + Chr$(10)` as a statement, including in the Then part of a single-line If
- **THEN** the whole sum is taken as the argument to Chr$ and raises 13

### Requirement: Measured intrinsic named arguments

The interpreter SHALL accept the intrinsic parameter names and required omissions measured in
[#4145](https://github.com/hexide-io/HexIDE/issues/4145), placing arguments in parameter order and
retaining positional values and optional defaults. Financial flags SHALL be named Due, arrays ValueArray,
and pointer operands Ptr. ChrB SHALL accept the conversions and odd-byte String uses scoped by
[#4576](https://github.com/hexide-io/HexIDE/issues/4576), refusing other uses with #1510; IRR and MIRR SHALL use the cash-flow models below.
Wrong names SHALL raise "Named argument not found" and omitted required arguments "Argument not optional"
as the statement runs. Named InStrB SHALL raise "Syntax error", named CallByName "Argument in ParamArray
may not be named", and named IMEStatus "Wrong number of arguments or invalid property assignment".

#### Scenario: Reordered financial parameters with omitted optionals
- **WHEN** `FV(Pmt:=-100, NPer:=12, Rate:=0.01)` executes
- **THEN** its value equals `FV(0.01, 12, -100)`

### Requirement: Measured control and form named arguments

The interpreter SHALL bind the measured early-bound control, form and Clipboard names in parameter order.
It SHALL raise measured compile errors as the statement executes and preserve existing method execution
refusals. Unmeasured names SHALL remain unimplemented under [#7723](https://github.com/hexide-io/HexIDE/issues/7723).

#### Scenario: Measured method signatures
- **WHEN** an early-bound control or form method receives named arguments
- **THEN** ListBox/ComboBox AddItem takes Item/Index and RemoveItem takes Index; TextBox/form Move takes Left/Top/Width/Height; ZOrder takes Position; form TextWidth takes Str; PictureBox ScaleX takes Width/FromScale/ToScale
- **AND** form TextWidth and form ZOrder execution remain explicitly unimplemented
- **AND** the additional early-bound control, form and Clipboard methods use the [measured signatures](../../../docs/MISSING_LANGUAGE.md#named-control-and-form-method-arguments-outside-the-baseline-inventory) from [#7584](https://github.com/hexide-io/HexIDE/issues/7584)

#### Scenario: A named call has a compile error
- **WHEN** an early-bound call uses an unknown or repeated name, or omits a required parameter
- **THEN** the measured compile error from [#1474](https://github.com/hexide-io/HexIDE/issues/1474) is raised as the statement executes
- **AND** a named argument to a measured parameterless method raises "Wrong number of arguments or invalid property assignment"

#### Scenario: AddItem evaluates its parameters in order
- **WHEN** `List1.AddItem Index:=F(1), Item:=F("c")` executes early-bound
- **THEN** F receives "c" before 1 and c is inserted at index 1

#### Scenario: A gap prevents a move
- **WHEN** `Text1.Move 200, Height:=400` executes
- **THEN** error 448 is raised and no position or size changes
- **AND** optional gaps in TextBox/form Move and PictureBox ScaleX raise 448 whether named or positional
- **AND** the same error applies to optional gaps in Move on the other measured controls, and in ScaleX and ScaleY on a form or PictureBox

#### Scenario: A gap reaches the method as an omission
- **WHEN** a named call to Show, PopupMenu or PaintPicture skips an optional argument before supplying a later one
- **THEN** binding passes the skipped argument to the existing method dispatch as omitted

#### Scenario: A late-bound control takes no names
- **WHEN** an Object holding a ListBox executes `o.AddItem Item:="late"`
- **THEN** error 448 is raised and the list stays unchanged
- **AND** all named method arguments on the measured control/form targets through Object or Variant raise 448, including repeated names
- **AND** `As Control` and `As VB.Control` ListBox AddItem and TextBox Move calls with names raise 448 without changing the target, while positional calls still work ([#4737](https://github.com/hexide-io/HexIDE/issues/4737), SP6 native/p-code, measuring PR #4753)
- **AND** a variable declared as the control's or form's own class (`As ListBox`, `As TextBox`, `As Form`, `As Form1`) binds the names
- **AND** a Collection retains its existing named binding

### Requirement: Measured straight-line and sum-of-years depreciation

The interpreter SHALL implement positional `SLN` and `SYD` calls with Double results matching
all measured rows in [#2524](https://github.com/hexide-io/HexIDE/issues/2524) bit for bit.
It SHALL accept their measured named parameters (#4145) and the argument/error rules measured in #4883.
For positive bases, `DDB` SHALL use #2524's approved closest model: exact rate, a Double spill at
`1 - rate`, financial-number power and exact book value and amount, returning the nearest Double
to the smaller of amount and book value minus salvage. It SHALL default Factor to 2, raise error 5
for zero life, zero factor, period outside 1 to life or the measured overflowing cost-minus-salvage case (#4883).
For long lives, and for a zero or negative base in periods 1 and 2, DDB SHALL return the measured bits or error number.
It SHALL give 0 for a zero or negative base's period 2, and SHALL refuse such a base past period 2.
It SHALL refuse non-finite inputs. [#4883](https://github.com/hexide-io/HexIDE/issues/4883)
It SHALL take the named arguments `Cost`, `Salvage`, `Life`, `Period` and `Factor`, as measured on SP6.

#### Scenario: Approved DDB rounding divergence
- **WHEN** a program evaluates `DDB(2400, 300, 10, 10)`
- **THEN** it returns Double with bits `40361F5F40D83791`
- **AND** Debug.Print displays `22.1225472000002`
- **AND** this is the documented exception approved in #2524 issuecomment-6954532512 to the [measured](../../../docs/vb6-fidelity-oracle/ddb-sln-and-syd.md) bits `40361F5F40D83797`


#### Scenario: Straight-line depreciation
- **WHEN** a program evaluates `SLN(30000, 7500, 10)`
- **THEN** it returns Double with bits `40A1940000000000`
- **AND** life zero raises error 5, while life -2 returns Double with bits `C0C5F90000000000`

#### Scenario: Fractional sum-of-years period
- **WHEN** a program evaluates `SYD(30000, 7500, 10, 2.5)`
- **THEN** it returns Double with bits `40AB2A8BA2E8BA2F`
- **AND** a period outside 1 to life raises error 5

### Requirement: Name resolution SHALL let user code shadow built-in functions
A name SHALL be resolved as a local variable or array first, then as a procedure defined in the project, and
only then as a built-in function.

VB6 resolves in that order, so a project defining its own function with the name of an intrinsic gets its
own. Resolving to the intrinsic instead would silently call different code than the developer wrote, in a
program that compiles and runs.

#### Scenario: A user function named like an intrinsic
- **WHEN** a project defines a procedure whose name matches a built-in function
- **THEN** calls resolve to the project's procedure

#### Scenario: A private sibling Sub named Reset
- **WHEN** `Class_Initialize` makes a bare `Reset` call and its class defines a private Sub named `Reset`
- **THEN** the interpreter SHALL call that Sub on the current instance

### Requirement: A procedure named like a statement of VB6's libraries SHALL be called in its place

`AppActivate`, `Beep`, `ChDir`, `ChDrive`, `DeleteSetting`, `FileCopy`, `Kill`, `Load`, `MkDir`, `Randomize`, `Reset`, `RmDir`, `SavePicture`,
`SaveSetting`, `SendKeys`, `SetAttr` and `Unload` aren't reserved words. Where a call of the name reaches a procedure of the program's own, or a
`Declare`, a bare statement SHALL call that, with any number of arguments and as every other call, and VB6's own SHALL NOT run. Measured in [a
procedure of your own named like a statement](../../../docs/vb6-fidelity-oracle/a-procedure-of-your-own-named-like-a-statement.md) (#8845).

#### Scenario: An own Kill
- **GIVEN** a module with `Sub Kill(ByVal s As String)`, and a file `a.txt`
- **WHEN** it runs `Kill "a.txt"`
- **THEN** its own Sub runs, and the file is still there

#### Scenario: Another module's
- **WHEN** another module has a Public Sub of the name, and this one has none
- **THEN** that Sub runs
- **AND** if the other module's is Private, VB6's own statement runs

#### Scenario: With arguments that the statement doesn't take
- **WHEN** a class with a `Sub Load()` runs `Load`
- **THEN** its own Sub runs
- **AND** without such a Sub the line is refused, and nothing is loaded
- **AND** under Compile On Demand it's refused when its procedure is called, and the rest of the program runs

#### Scenario: A wrapper
- **GIVEN** a module with `Sub Kill(ByVal f As String)` that runs `VBA.Kill f`
- **WHEN** the program runs `Kill "a.txt"`
- **THEN** its own Sub runs, and the file is deleted

#### Scenario: Another thing of the name
- **WHEN** a variable, a constant, a property, a control, a form, an Enum or a module that this procedure can see is named `Kill`, and it runs `Kill "a.txt"`
- **THEN** the statement is refused with VB6's message, and the file is still there
- **AND** one that it can't see, such as another module's Private variable or a control on another form, isn't in the way

#### Scenario: At a line's start with a colon
- **WHEN** a line begins with `MkDir:`
- **THEN** it's a label, also beside an own `Sub MkDir`

### Requirement: A name with a colon at a line's start SHALL be a label unless it's a reserved word
At the start of a line, or after a line number that has no colon of its own, the interpreter SHALL read a name and a colon as a
label, whatever else the name means: a function of the library, one of the program's own procedures, or a form's method.
`DoEvents` is a reserved word, so `DoEvents:` SHALL run DoEvents. Any name in brackets SHALL be a label, and a jump SHALL find it
with the brackets or without. All of it is measured word by word (#9121).

#### Scenario: A loop that waits
- **WHEN** a procedure has `DoEvents: Sleep 10` on two of its lines
- **THEN** both run DoEvents, and then sleep
- **AND** neither is a label, so nothing is declared twice

#### Scenario: Before a line that closes a block
- **WHEN** a block's only line is `DoEvents: Loop`, `DoEvents: Next` or `DoEvents: End If`
- **THEN** DoEvents runs, and the block closes

#### Scenario: A word that is a keyword elsewhere
- **WHEN** a line begins with `Output:`, `Read:`, `Step:` or `Text:`
- **THEN** it's a label, and `GoTo Output` reaches it

#### Scenario: A name in brackets
- **WHEN** a line begins with `[Foo]:` or `[DoEvents]:`
- **THEN** it's a label, and `GoTo Foo` and `GoTo [DoEvents]` reach them
- **AND** `Foo:` beside `[Foo]:` in one procedure is refused with "Duplicate declaration in current scope"

### Requirement: A bare procedure read takes precedence over a library constant
When a bare name in an executable expression reaches procedure lookup, the interpreter SHALL call a
visible project Function or Property Get ahead of a library constant of the same name if the procedure
has no parameters or every parameter is Optional.
A parameterless Declare Function SHALL also take precedence and use the existing Declare call handling.
The current module's procedures are visible at any visibility, and other standard modules contribute
their Public procedures. This order follows the [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/issues/7925).

#### Scenario: A class reads its own Color getter
- **GIVEN** a class defines `Property Get Color() As Long`
- **WHEN** code in the class reads `Color` as a bare name in an expression
- **THEN** the interpreter SHALL run the getter on the current instance and return its value

### Requirement: CallByName SHALL dispatch class and implemented in-box members
`CallByName` SHALL support Collection `Count` without arguments, `Add` with one to three arguments,
`Remove` and `Item` with one index through VbMethod (#4688, measured native and p-code; oracle PR #4690),
and `Err.Number` through VbGet, as expressions or statements, bare or VBA-qualified (#2519).
Collection object results SHALL retain identity for Set and TypeName; a C1 instance with no default member
used without Set SHALL raise 438. Collection Add/Remove as values SHALL return Empty.
Count with arguments and Item without an index SHALL raise 450, independently of late-bound Count
arity error 451. Unknown Collection VbMethod names and Item via VbLet SHALL raise 438.
Other Collection errors SHALL pass through unchanged.
Class instances SHALL support public scalar field Get/Let, Property Get/Let/Set and method calls through the
same procedure binder as direct calls, preserving conversions, Optional, ParamArray and ByRef writeback.
Class object results SHALL be returned for Set; a Collection result used as a value raises 450.
A Sub used as a value SHALL return Empty. Missing or empty class member names and call types 0/16 raise 438;
Get on a method raises 450, too few arguments 449, and too many 450.
Intrinsic control and form access SHALL share the parse-tree property and method helpers
([SP6 native/p-code measurements](../../../docs/vb6-fidelity-oracle/callbyname.md), and
[every name on every control](../../../docs/vb6-fidelity-oracle/every-name-on-every-intrinsic-control-through-callbyname.md), #4520 and #7569).
Names SHALL be case-insensitive. Call type 3 SHALL reach properties and methods. Call types other than 1, 2, 3, 4 and 8
SHALL raise 438, and VbLet or VbSet without a value 446, before the name is looked at.
A removed control SHALL raise 735 before dispatch.

A name on an intrinsic control SHALL be looked for in this order (#7569): a member the project's own provider adds; a measured
exception; and the control's list in VB6's type library. A name in none of them SHALL raise 438 for every call type.
The arguments SHALL be checked by how the list declares the member. An argument a property doesn't take SHALL raise 385, or 344
where the property was reached as the default; an indexed property without its index 385; a method given too few or too
many 450. VbLet on a property with no Let SHALL raise 383 for hWnd, hDC, ListCount, NewIndex, SelCount and List, and 382 for the
rest. A member VB6 answers and HexIDE hasn't modelled SHALL refuse as not implemented, and SHALL NOT raise 438.

An empty name or `_Default` SHALL resolve the measured control default. Reading the write-only OLE
default SHALL raise 394. A form's default takes
a control index and SHALL raise 450 without one. A named control array Get SHALL return the array
without an index and its element with one. Form user code SHALL use the instance procedure binder
for Public methods and accessors, including indexed Get and the final value argument of indexed
Let and Set. Public form fields SHALL support Get and Let, with Set for Variant and Object fields.
Let of an object into a form's Object field SHALL raise 450. Private form members and event procedures SHALL raise 438.
[Follow-up SP6 measurements](https://github.com/hexide-io/HexIDE/pull/7774).

Object results SHALL preserve identity for Set. A TextBox consumed by a Let assignment SHALL read Text,
a Font its Name, and a form without its default index SHALL raise 450. VbSet and object VbLet SHALL
use the measured Picture, DragIcon, MouseIcon and Font stores. Nothing SHALL clear a picture. On Font, Nothing SHALL raise 380 with
VbSet and 13 with VbLet, and anything else that isn't a Font, a String included, 13 with VbSet. A bitmap given to an icon SHALL raise 380.
VbSet SHALL move the measured control to its Container, and SHALL raise 383 on Parent and 438 on a String property.
Members missing from the runtime model, including CheckBox.Alignment and Frame.BorderStyle,
SHALL keep their direct access refusals. CallByName on Data awaits runtime support for the control.
Private and Friend methods and existing property accessors on ordinary class instances SHALL raise 438 (#6826).
Private fields, non-scalar fields, field Set/indexing and
unavailable accessors SHALL refuse as not implemented. So SHALL other unmeasured member/call-type/arity
combinations, omitted arguments and name/call-type conversions. Named arguments SHALL raise the compile
error "Argument in ParamArray may not be named" as the statement runs (#4145).

#### Scenario: A name that isn't on the control's list
- **WHEN** a program runs `CallByName(Label1, "Text", VbGet)`, or `CallByName Label1, "Text", VbLet, "x"`
- **THEN** each raises 438

#### Scenario: Collection lookup by name
- **WHEN** a Collection receives `CallByName k, "Add", VbMethod, "a", "ka"`
- **THEN** `CallByName(k, "Item", VbMethod, "ka")` returns String `a`
- **AND** Get on Count or Item raises 438

#### Scenario: Class ByRef call
- **WHEN** `n As Integer` holds 4 and `CallByName c, "Twice", VbMethod, n` calls a method that doubles its ByRef argument
- **THEN** the caller's n holds 8

#### Scenario: Object property identity
- **WHEN** `CallByName c, "O", VbSet, k` assigns a Collection to a class object property
- **THEN** `Set got = CallByName(c, "O", VbGet)` returns that same Collection

#### Scenario: Receiver and name errors
- **WHEN** CallByName receives Nothing, a scalar receiver, or a Variant Null name respectively
- **THEN** it raises 5, 424, or 94 respectively

### Requirement: A late-bound assignment SHALL convert Boolean and Null as VB6's does
An assignment to an intrinsic control's property, or to a form's String property, through Object, Variant or Control, `Controls(name)`, a
control reached through `As Form`, or CallByName SHALL store True and False in a String property as "-1" and "0", and SHALL raise 13
for Null in any property. Early binding SHALL store "True" and "False", and raise 94
([measurements](../../../docs/vb6-fidelity-oracle/every-name-on-every-intrinsic-control-through-callbyname.md), #7569). An `As Form` variable's own properties are early-bound.

#### Scenario: A Caption given a Boolean
- **GIVEN** `o As Object` holding `Command1`
- **WHEN** a program runs `o.Caption = True`, then `Command1.Caption = True`
- **THEN** Caption is "-1" after the first and "True" after the second

#### Scenario: Null through Object
- **WHEN** a program runs `o.Tag = Null`, then `Command1.Tag = Null`
- **THEN** the first raises 13 and the second 94, and Tag keeps its value

#### Scenario: A list's AddItem
- **WHEN** a program runs `o.AddItem True` with `o As Object` holding `List1`, then `List1.AddItem True`
- **THEN** the items added are "-1" and "True", and `o.AddItem Null` raises 13

#### Scenario: Move given Null
- **WHEN** a program runs `Label1.Move Null` and `Label1.Move 200, Null`, and both through an Object
- **THEN** the first raises 94 and the other three 13, and nothing moves

### Requirement: A value given to a class's member through an object SHALL be converted as COM converts it
A `Public` variable, a `Property Let` and a `ByVal` argument of a class, a form's own code or a UserControl, reached through Object,
Variant or CallByName, SHALL raise 13 for Null where the declared type can't hold it, and SHALL take text for a Date as a date only, not
as a number, raising 13 otherwise and 6 for a number past the Date range (#8211,
[measurements](../../../docs/vb6-fidelity-oracle/true-null-and-a-date-into-a-member-through-an-object.md)). A Boolean SHALL stay "True" or "False" in their Strings. Through the class's own
type, and in the class's own calls, a value SHALL convert as a store does. An argument passed `ByRef` is converted here, where VB6 raises 13.

#### Scenario: Null into a String variable of a class
- **GIVEN** `k As K1`, `o As Object` holding the same object, and `Public S As String` in K1
- **WHEN** a program runs `o.S = Null`, then `k.S = Null`
- **THEN** the first raises 13 and the second 94, and S keeps its value

#### Scenario: A class calling itself
- **WHEN** a program calls a method through an Object, and that method passes Null to another of its class's methods, by name or through `Me`
- **THEN** the inner call raises 94

#### Scenario: A number as text
- **WHEN** `o.T = "7"` runs, with `Public T As Date`
- **THEN** 13 is raised, where `k.T = "7"` stores 6 January 1900

### Requirement: Clearing a CommandButton's Value SHALL do nothing
Storing False, or a value that converts to it, in a CommandButton's `Value` SHALL raise nothing and no event, and `Value` SHALL read False
after any store (#8000, the same measurements).

#### Scenario: Value set to False
- **WHEN** a program runs `Command1.Value = False`
- **THEN** no error is raised, `Command1_Click` doesn't run, and the program goes on

### Requirement: Class member dispatch SHALL respect Private and Friend visibility
Statement calls, explicit `Call` and expression reads of ordinary class procedures and property getters SHALL
check visibility as the statement executes. The rules follow the [SP6 native and p-code measurements](../../../docs/vb6-fidelity-oracle/a-classs-private-and-friend-members-called-from-outside.md) for #6826.

#### Scenario: Object or Variant receiver
- **WHEN** a call or read through Object or Variant reaches a Private or Friend member, including an Object holding `Me` inside the class
- **THEN** the interpreter raises 438 before executing the member

#### Scenario: Class-typed receiver
- **WHEN** a call or read from another module uses a reference declared as the class's own type, or the class uses `Me`
- **THEN** a Private member raises the compile error "Method or data member not found" as the statement executes
- **AND** a Friend member is accessible within the same project through the class's own type

### Requirement: A ByRef parameter SHALL share a variable and copy a value
A ByRef parameter given a variable SHALL share it. One given a control by its name on its form, or `Me`, SHALL hold a copy, since
neither is a variable (measured, native and p-code, #8106). So SHALL an element of a ParamArray. A member set through the parameter SHALL still reach
the control or the form. The copy SHALL be of the parameter's own type, so a parameter of a class refuses an object of another with 13, and an object the
procedure puts in it SHALL be released when the call ends, by an error too.

#### Scenario: A procedure that sets a parameter given a control
- **WHEN** `P Text1` calls a Sub whose untyped or typed ByRef parameter `a` runs `Set a = Nothing`
- **THEN** `a` is Nothing in the Sub, and `Text1` is unchanged on the caller's form

#### Scenario: A procedure that sets a parameter given a variable that holds a control
- **WHEN** `Set v = Text1` runs before `P v`, and the Sub runs `Set a = Nothing`
- **THEN** `v` is Nothing, and `Text1` is unchanged

#### Scenario: An object put in a parameter given a control
- **WHEN** `P Text1` calls a Sub that runs `Set a = New D` and ends
- **THEN** D's Class_Terminate runs before the caller's next statement

### Requirement: Passing a field ByRef SHALL lock the arrays indexed on the way to it
A ByRef argument that aliases a field of an array's element, or an element of that field's array, SHALL lock
each array indexed on the way to the argument. A `ReDim`, `ReDim Preserve` or `Erase` that would otherwise change
a locked array SHALL raise error 10 and preserve its contents. The call SHALL release its locks when it exits,
including on error.

#### Scenario: A field passed through With
- **WHEN** a call inside `With ua(1)` passes `.L` ByRef and the procedure attempts to resize `ua`
- **THEN** the resize raises 10, and writing to the parameter updates `ua(1).L` ([VB6 measurements for #7944](../../../docs/vb6-fidelity-oracle/a-udt-field-passed-byref.md#a-field-of-an-arrays-element-passed-byref-locks-the-array-2026-12-23-7944-make-native-and-p-code-sp6))

#### Scenario: A With on an array's element
- **WHEN** `With ua(1)` is entered, and something resizes or erases `ua`, a dynamic array, before the procedure ends
- **THEN** it raises 10 until the With's `End With`, and until the end of the procedure where the With was jumped out of
  ([VB6 measurements](../../../docs/vb6-fidelity-oracle/what-a-with-holds.md))

#### Scenario: Erasing a fixed array
- **WHEN** a call or a With is on an element of a fixed array, and the array is erased
- **THEN** the array is cleared, and the parameter or the With reads the cleared element

#### Scenario: A sibling array field remains free
- **WHEN** a call passes `ua(1).L` ByRef and the procedure resizes `ua(1).A`
- **THEN** the resize succeeds and writing to the parameter updates `ua(1).L`

### Requirement: A TextBox's Alignment and BorderStyle SHALL place and frame its text
A TextBox SHALL place each line of its text on the left, on the right or in the centre as its Alignment says, 0, 1 or 2, and SHALL draw no edge with BorderStyle 0.
A MultiLine box that isn't aligned to the left SHALL wrap and show no horizontal scroll bar, whatever ScrollBars says. Code SHALL read both as Integers
and set them; a number outside 0 to 2, or 0 and 1, SHALL raise 380 and leave the box as it was. A new Alignment SHALL put the selection at 0 and
SHALL raise Change in a one-line box, and in a MultiLine one whose text isn't the form's; a new BorderStyle SHALL do neither. A disabled box SHALL
keep its back colour and grey its text (measured, native and p-code, #8901).

VB6 raises Change once more for a new Alignment, before the box has its text back, and Text reads as the form's own then. HexIDE leaves that one out.

#### Scenario: Amounts on the right
- **WHEN** a form saves a TextBox with `Alignment = 1`
- **THEN** its text ends three pixels from the right edge with a 3-D border, two with a flat one, and at the edge without a border

#### Scenario: A new Alignment from code
- **WHEN** code runs `Text1.Alignment = 2` on a one-line box with a selection
- **THEN** SelStart and SelLength read 0
- **AND** Text1_Change runs once

### Requirement: A TextBox's PasswordChar SHALL hide its text
A TextBox whose PasswordChar holds a character SHALL draw that character for each one of its text, whether the form saves it or code sets it, and in a
MultiLine box too. Text and SelText SHALL stay the real text, and Copy and Cut SHALL leave the text and the clipboard as they were. PasswordChar SHALL
take one character or none: more SHALL raise 380 and keep the old one (measured, native and p-code, #8898).

#### Scenario: A password typed on a login form
- **WHEN** a TextBox saved with `PasswordChar = "*"` holds "secret"
- **THEN** it shows six stars, and `Text1.Text` is "secret"

#### Scenario: Two characters
- **WHEN** `Text1.PasswordChar = "ab"` runs
- **THEN** it raises 380, and PasswordChar is what it was

### Requirement: A Type's array is handed to a procedure as a plain array is
An array that is a field of a Type, written with empty parentheses or without, SHALL be the array itself for a parameter that takes it ByRef: one
`As Variant`, an untyped one, a ParamArray and an array of its type. One with fixed bounds SHALL raise 10 for `ReDim` there. Through a Variant
parameter that shares an array, and through an element of a ParamArray that does, a store of the whole SHALL take an array of the same type, SHALL raise 458 for
anything else and 13 for `Set`, and SHALL leave the array as it was. The rule is measured in [a Type's array handed to a
parameter](../../../docs/vb6-fidelity-oracle/a-udt-field-passed-byref.md#a-types-array-handed-to-a-parameter-with-and-without-empty-parentheses-2026-12-26-9014-make-native-and-p-code-sp6).

#### Scenario: A sort
- **WHEN** `Sort r.Names()` runs, with `Sub Sort(x As Variant)` swapping `x(i)` and `x(j)`
- **THEN** `r.Names` is sorted afterwards

#### Scenario: A number stored over the array
- **WHEN** the procedure runs `x = 5`
- **THEN** 458 is raised, and the caller's array holds what it held

#### Scenario: A number stored over an array in a ParamArray
- **WHEN** `S a` runs, with `Sub S(ParamArray p())` that runs `p(0) = 5`, and `a` declared as an array
- **THEN** 458 is raised, and `a` holds what it held. Where `a` is a Variant with an array in it, it's 5 afterwards

### Requirement: An object in parentheses SHALL be given as its default member
An object in parentheses SHALL be the value of its default member, in an argument and anywhere else. A class with
none SHALL raise 438, Nothing SHALL raise 91, and a form SHALL be its Controls. An object that a call, a late-bound member or a
Collection hands back in a Variant SHALL be given as it is. So SHALL a Variant variable's object wherever it is taken by value: by Set, by Is, by
a ByVal parameter of any type, by every parameter of a late-bound call, by the index of a Property that takes it ByVal, by the right-hand side
of a Property Let, and by a RaiseEvent for a ByVal parameter. Where a reference to a Variant is passed, as to a ByRef parameter, a ParamArray,
CallByName or a function of the library, the variable SHALL give its value. A call's Variant given to a ByRef parameter declared as an object
SHALL raise 438 for a class with no default member (measured, native and p-code, #8106, #8155, #8885).

#### Scenario: A class with no default member
- **WHEN** `P (c)` runs, and c's class has no default member
- **THEN** it raises 438, and P doesn't run

#### Scenario: A control named on its form, and one from a Collection
- **WHEN** `P (Text1)` and `P (list(1))` run, and list holds Text1
- **THEN** P is given the text by the first, and the TextBox by the second

#### Scenario: A Variant variable given to a ByVal and to a ByRef parameter
- **WHEN** `For Each v In shapes` runs `Draw (v)`, and the shapes' class has no default member
- **THEN** `Draw(ByVal s As Variant)` is given the shape
- **AND** the call raises 438 when Draw's parameter is ByRef

#### Scenario: The same Sub reached early and late
- **WHEN** `Sub TakeR(x As Variant)` of a class runs as `h.TakeR (v)` and as `l.TakeR (v)`, with l As Object and v a Variant whose object has no default member
- **THEN** the first raises 438
- **AND** the second gives TakeR the object

### Requirement: ReDim SHALL release what the variable held
A ReDim that replaces a variable's value SHALL release the object it held, or each object its array held in the order it holds them, before it puts the new
array in place. One that fails and leaves the
variable as it was SHALL release nothing (measured, native and p-code, #8106).

#### Scenario: ReDim over an object
- **WHEN** a Variant holds the only reference to an object and `ReDim v(2)` runs
- **THEN** the object's Class_Terminate runs before the next statement
- **AND** `ReDim v(-1)`, which raises 9, leaves the object in `v`

### Requirement: Erase SHALL release what an array holds
Erase SHALL release each object, Collection or array an array's elements hold, first to last, before the next statement, whatever the element type. The array
SHALL still have its bounds meanwhile. A Variant element SHALL be Empty by the time its object is released, and an array of objects SHALL keep its elements until
all are released (measured, native and p-code, #7929).

#### Scenario: Erase of an array in an element
- **GIVEN** `w(1) = Array(1, 2)`, with `w` a Variant array
- **WHEN** `Erase w(1)` runs, or `Erase p(0)` in a procedure with `ParamArray p()` that was given `w(1)`
- **THEN** the array in `w(1)` has no bounds afterwards, and an element that holds no array raises 13
  ([VB6 measurements for #9018](../../../docs/vb6-fidelity-oracle/erase-of-an-array-in-an-element.md))

#### Scenario: Erase of several arrays
- **WHEN** `Erase a, b, c` runs
- **THEN** `c` is erased first and `a` last, and an error in the middle leaves the ones before it as they were

#### Scenario: Erase of a fixed Variant array
- **WHEN** `Dim v(2)` holds three objects and `Erase v` runs
- **THEN** each object's Class_Terminate runs in turn before the next statement
- **AND** `UBound(v)`, read from one of them, is 2

### Requirement: A procedure SHALL release its variables' objects when it ends
A procedure SHALL release the objects its locals and ByVal parameters hold as it ends, by an error too, and an undeclared variable's as a declared one's.
The order SHALL be VB6's, which depends on the names and not on where they're declared (measured, native and p-code, #8014). A procedure declared Static
SHALL keep its undeclared variables for the next call, as it keeps the declared ones.

#### Scenario: An undeclared variable holds the only reference
- **WHEN** a Sub in a module with no Option Explicit runs `Set o = New K` and ends
- **THEN** K's Class_Terminate runs before the caller's next statement

#### Scenario: Declaration order doesn't matter
- **WHEN** a Sub declares `Dim d2 As K` and then `Dim d1 As K`, and both hold an object as it ends
- **THEN** d1's object is released first, as when they are declared the other way round

### Requirement: Empty parentheses SHALL preserve a declared whole array
A declared array named with empty parentheses SHALL evaluate as the whole array. Array parameters and
ByRef Variant parameters SHALL share it; ByVal Variant parameters and a Let into a Variant SHALL copy it.
A Variant holding an array, named with empty parentheses, SHALL raise "Expected Sub, Function, or Property"
when the statement executes (measured, #2474). Passing a ParamArray as `T a()` to another ParamArray
SHALL pass one element holding a copy of the array (measured native and p-code, #2474; #2532).

#### Scenario: Passing the whole array
- **WHEN** `S arr()` or `Call S(arr())` passes `Dim arr(2) As Long` to `S(x() As Long)`
- **THEN** `UBound(x)` is 2 and adding 1 to `x(0)` changes the caller's element to 1

#### Scenario: Reading and copying the whole array
- **WHEN** `w = arr()` assigns that array into a Variant
- **THEN** w is a Long() with upper bound 2 and changing its elements leaves arr unchanged

#### Scenario: Forwarding a ParamArray with empty parentheses
- **WHEN** a procedure passes its ParamArray as `T a()` to another ParamArray
- **THEN** the callee receives one element holding the array
- **AND** writing through that element leaves the caller's ParamArray unchanged

### Requirement: A name read through a type character SHALL be the name's own read
A variable, constant, Enum member, parameter or array read with a type-declaration character (`s$`, `i%`,
`a%(1)`) SHALL be read as the name without it, and SHALL raise VB6's compile error "Type-declaration character
does not match declared data type" when the character is not the name's type. A name nothing declares SHALL be
declared by the read, with the character's type.

Measured on vb6.exe, native and p-code (`docs/vb6-fidelity-oracle/a-name-read-with-a-type-character.md`, #742).

#### Scenario: A String read through its character
- **WHEN** `Dim s As String` holds "x" and the program reads `s$`
- **THEN** the read SHALL give the String "x"

#### Scenario: A character the name's type does not match
- **WHEN** the program reads `v%` for `Dim v As Long`, or `v$` for a Variant
- **THEN** the interpreter SHALL raise the compile error "Type-declaration character does not match declared data type"

#### Scenario: A type that takes no character
- **WHEN** the program reads a Variant, an object, a Byte, a Boolean or a Date through any character
- **THEN** the interpreter SHALL raise the same compile error

#### Scenario: An undeclared name under Option Explicit
- **WHEN** a module with `Option Explicit` reads `u%` and nothing declares `u`
- **THEN** the interpreter SHALL raise "Variable not defined"

#### Scenario: An undeclared name read through a character
- **WHEN** a module without `Option Explicit` reads `z@` before anything declares `z`
- **THEN** the read SHALL give the Currency 0, and a bare `z` after it SHALL read the same Currency

#### Scenario: A ByRef argument written with its character
- **WHEN** `Bump i%` passes an Integer `i` to `Sub Bump(n As Integer)`, which adds 1 to `n`
- **THEN** `i` SHALL be 1 greater afterwards

### Requirement: Runtime errors SHALL be trappable and SHALL carry VB6's error numbers
Runtime failures SHALL be raised as trappable VB6 errors carrying the standard error number and description,
and the engine SHALL support VB6's error-handling statements, including continuing at the next statement,
transferring to a handler, retrying, clearing the handler, and raising an error explicitly.

Error handling is not an edge case in VB6 — it is how ordinary programs are written, and the surrounding
tooling depends on it too. An engine whose failures cannot be trapped forces every demonstration to be a
program that never fails.

#### Scenario: Continuing past a failing statement
- **WHEN** the program has asked to continue at the next statement on error
- **THEN** the failing statement is skipped and the error's number is readable afterwards

#### Scenario: Transferring to a handler
- **WHEN** an error occurs while a handler is active
- **THEN** control transfers to the handler, which can inspect the error, retry, or continue

#### Scenario: An arithmetic failure
- **WHEN** an arithmetic operation overflows or divides by zero
- **THEN** it raises a trappable error with VB6's number for that condition

#### Scenario: A member on a non-object Variant
- **WHEN** a member is called, read or assigned on a Variant holding Empty, Null, an Integer, a String or an array
- **THEN** it SHALL raise trappable error 424 (Object required)
- **AND** a Nothing receiver SHALL raise 91, while an unknown Collection member or a missing form member through Object SHALL raise 438

#### Scenario: A member a class doesn't have
- **GIVEN** an instance of a class with no `Foo`, held in an `Object` or a Variant, under `On Error Resume Next`
- **WHEN** `Foo` is read, set or called through it
- **THEN** it SHALL raise trappable error 438 and the program goes on (#7910)
- **AND** a variable or Const the class doesn't declare Public SHALL do the same, and keep its value
- **AND** so SHALL a name that only other modules declare, ambiguous or not
- **AND** through a variable of the class's own type, reading, setting or calling a member it doesn't have is the compile error

#### Scenario: A member that is there but can't be used that way
- **WHEN** a class's Public member is stored in, set or read through an `Object` or a Variant, and has no accessor for it
- **THEN** a Property with only a Get SHALL be run, and the value stored in the returned object's default member, as measured
- **AND** otherwise it SHALL raise 450, or 451 where the Get ran and what it returned can't take the value (#7910)
- **AND** through a variable of the class's own type the Get, or a Function, SHALL be run the same way, and what it returned SHALL be
  91 for Nothing and 424 for a value
- **AND** only an accessor that the result shows SHALL take the value: a Private or a Friend Let never does through an `Object`

#### Scenario: The line an error was raised on
- **WHEN** an error is raised on line 20 of a numbered procedure or below it with no number between, or in a procedure
  it called there, and that procedure's handler reads `Erl`
- **THEN** `Erl` SHALL read 20, a Long, until an `On Error` statement, a `Resume` or leaving the handler sets it to 0;
  `Err.Clear` SHALL leave it (measured, #2528)

#### Scenario: Diagnostic type names
- **WHEN** an interpreter diagnostic formats a value's type
- **THEN** it SHALL print the inner type name and array suffixes without an internal `Left` or `Right` wrapper
- **AND** member-not-found diagnostics SHALL omit the receiver type, retaining the member and, for assignment, variable name

### Requirement: Parse-time compile errors carry their file location
A compile error leaving `BasicInterpreter.Parse` with a `Line` SHALL carry an `ErrorLocation` with the module
being parsed and that line, counted from the top of the whole file as the code window numbers it (#3960).
The exception type SHALL remain unchanged. A compile error without a line SHALL remain unlocated. A compile error
deferred to its procedure's first call SHALL keep that line for the halt.

#### Scenario: A project fails to start while parsing
- **WHEN** a syntax error that still fails the start, such as one outside any procedure, or a classic-dialect refusal,
  is found while parsing a standard module, class or form
- **THEN** the failed start exposes that module and whole-file line through `FailureLocation` while reporting
- **AND** `get_last_runtime_error` returns them in its `module` and `line` fields
- **AND** the compile-error dialog still offers only End

### Requirement: Parse failures report the classified message and carry parser detail separately
After `Compile error:`, parse failures SHALL show the classified VB6 message, defaulting to `Syntax error`.
`ParserDetail` and `get_last_runtime_error.parserDetail` SHALL retain the parser's explanation and position.
For a located failed start, the IDE SHALL place the caret on the reported line before the dialog or name the module
and line in the dialog. Block pairing SHALL use block keywords within each procedure and ignore single-line If.
Language-server diagnostics SHALL stay unchanged.

#### Scenario: An unclosed block If
- **WHEN** parsing fails for a block If without End If
- **THEN** the first diagnostic line is `Block If without End If`
- **AND** the exception's `ParserDetail` retains the parser's own explanation and position
- **AND** the reported line is the procedure's End Function

[VB6 measurements for #4415 and #830](../../../docs/vb6-fidelity-oracle/what-make-says-for-a-syntax-error-or-an-unbalanced-block.md).

### Requirement: Saved designer property names parse at startup

When parsing a form or UserControl's designer block, the interpreter SHALL accept the saved property names
`_Band(0).Cols`, `Name:1` and `Tab(0)ContCtrlCap(1)` recorded in [#7129](https://github.com/hexide-io/HexIDE/issues/7129).
The form reader and UserControl property bag interpret the saved data.

#### Scenario: Starting a project with one of the saved property lines
- **WHEN** the interpreter parses a form or UserControl with one of these property lines
- **THEN** it parses the line as part of the designer block and continues to the module's code

### Requirement: Unimplemented language surface SHALL fail clearly
Where the engine does not implement part of the language, it SHALL fail in a way that identifies what is
missing, and SHALL NOT silently substitute different behaviour. The failure SHALL reach the developer, and an
error handler in the program SHALL NOT be able to trap it. A form holding a control the engine cannot create
SHALL be refused the same way, before any of its controls is placed, naming each control it cannot create.
A control the engine leaves out by design SHALL be named with the reason for its exclusion and the issue
that records the decision. No control is currently left out by design ([#7446](https://github.com/hexide-io/HexIDE/issues/7446)).
A control that shows nothing and does nothing until code uses it, and that the engine can hold but not work, SHALL be
created instead, and each use of a member of its own SHALL stop the program as any unimplemented feature does.
A control carrying DataSource SHALL likewise refuse the form before placement, naming the control and data source and stating that data binding is not implemented (#859).

The engine is deliberately incomplete, so meeting its edge is a normal outcome rather than an exceptional
one. A clear stop tells the developer they have found the boundary and lets them decide what to do; a silent
approximation tells them the feature works and lets them build on an answer that is wrong. Where an
approximation genuinely is the best available option, it is documented as one rather than presented as
fidelity.

A handler must not see the failure, because all a handler could do with it is carry on past a statement that
never ran, which is the silent substitution this requirement forbids. The failure is a fact about the engine,
not about the program, so it carries no VB6 error number for the program to branch on. And it has to reach the
person running the program: a failure that only the engine's log records is, at the keyboard, a statement that
silently did nothing (hexide-io/HexIDE#754).

A control the engine cannot create is the same edge reached through a form rather than a statement. Leaving it out
runs a different program, whether or not the code names it, so the form is refused rather than built without it
(hexide-io/HexIDE#857). A control nested inside one is named too, even of a kind the engine creates elsewhere,
because nothing inside an uncreatable control is read.

#### Scenario: Using a feature the engine does not implement
- **WHEN** a program uses a language feature the engine does not implement
- **THEN** it stops with an error identifying the unimplemented feature
- **AND** when reached through a statement, the error text SHALL append `at <statement>`, naming the
  innermost failing statement from its own source rather than its caller (#758)

#### Scenario: Under an error handler
- **WHEN** a program that has asked to continue at the next statement on error, or that has a handler active,
  uses a language feature the engine does not implement
- **THEN** it stops just the same, neither skipping the statement nor entering the handler

#### Scenario: Reference cleanup during an unimplemented fault
- **WHEN** an unimplemented feature fails while statement temporaries or procedure-owned references exist
- **THEN** cleanup skips Class_Terminate, preserving the original failure even if that hook would raise a trappable error

#### Scenario: In a running IDE
- **WHEN** a program running in the IDE reaches an unimplemented feature, in an event procedure or in Sub Main
- **THEN** the run ends and the developer is shown that the engine does not implement what the program reached

#### Scenario: A deliberate approximation
- **WHEN** the engine answers with an approximation because the real behaviour is unavailable to it
- **THEN** that approximation is documented at the point of implementation rather than presented as faithful

#### Scenario: A form holding a control the engine cannot create
- **WHEN** a form holding a control the engine cannot create is built to run, as the startup form or because the
  program loads it, under an error handler or not
- **THEN** it is refused before any of its controls is placed, naming every control it cannot create, nested ones
  included

#### Scenario: A form holding a Winsock, an Internet Transfer control or an MSComm
- **WHEN** a form holding one of these (#6394, #6395, #9039) is built to run, on its own, in a control array, in a container or on an MDI form
- **THEN** the form opens and its program runs, because until its code uses the control it's the same program
- **AND** reading, setting or calling a member of the control's own stops the program past any error handler, and the message names the control
  and the member, whichever way the code reached it: by name, inside With, through Controls, an array, an argument or another variable
- **AND** the control as a value stops the program at its default member
- **AND** a Winsock's `State` reads 0 and its `Close` does nothing, as in VB6 on one that isn't connected, because no program can have opened it
- **AND** what VB6 gives every control answers as in VB6, and a member that VB6's control lacks is VB6's own error
- **AND** the form is saved with every line of the control as it was

#### Scenario: A form holding the WebBrowser control
- **WHEN** a form holding `SHDocVwCtl.WebBrowser` is built to run
- **THEN** the refusal names the control as not implemented yet and cites #6995
- **AND** the heading says HexIDE does not implement this yet, including when the refusal also names other controls

[VB6-saved control type](../../../docs/vb6-fidelity-oracle/serialization--file-format-fidelity.md#an-ocx-bearing-form-saved-by-hexide-and-opened-by-vb6exe-2026-11-21-160-sp6).
The Windows COM hosting decision supersedes the earlier exclusion for this control.
[Hosting decision (#6995)](https://github.com/hexide-io/HexIDE/issues/6995),
[earlier exclusion (#1081)](https://github.com/hexide-io/HexIDE/issues/1081).

#### Scenario: A form holding a data-bound control
- **WHEN** a form containing a control carrying DataSource is built to run, including a control nested in a Frame
- **THEN** it is refused before any control is placed, naming the control and source and explaining that data
  binding is not implemented
- **THEN** F5 reports the refusal to the developer, and a made program shows it in its error box

### Requirement: Measured empty statements and labelled End If SHALL run

The interpreter SHALL execute the measured leading-colon and spaced-empty-statement forms from issue #223.
It SHALL treat `If True Then:` with no statement on that line as an empty single-line If, allowing the next
line to execute independently. Falling through a label immediately before `End If` SHALL close the block
without calling the label as a procedure.

#### Scenario: Leading empty statements
- **WHEN** `:  :  : Debug.Print "A"` executes
- **THEN** it prints `A`

#### Scenario: Empty single-line If
- **WHEN** `If True Then:` is followed by `Debug.Print "A"` on the next line without an `End If`
- **THEN** it prints `A`

#### Scenario: Fall through a labelled End If
- **WHEN** a true If prints `T` and closes with `Fin: End If`, followed by a print of `AFTER`
- **THEN** it prints both `T` and `AFTER` without attempting to call `Fin`

### Requirement: Measured same-line If branches SHALL run

The interpreter SHALL accept the measured empty branches, same-line ElseIf statements, and implicit
line-number jumps. In a single-line If, it SHALL execute the statements after `Else:` as the Else branch,
including when Then is empty, contains statements, or specifies a line-number target.
[#5872](https://github.com/hexide-io/HexIDE/issues/5872)

Under `On Error Resume Next`, an error in one of a single-line If's statements SHALL go on to the next statement of the
same branch, as an error in a block does ([measured, #9036](../../../docs/vb6-fidelity-oracle/resume-next-in-a-one-line-if.md)).

#### Scenario: An error on the line under Resume Next
- **WHEN** `If True Then Kill missing: Debug.Print "B" Else Debug.Print "C"` runs under `On Error Resume Next`
- **THEN** it prints `B`, and `Err.Number` is 53

#### Scenario: Empty Then and Else
- **WHEN** `If x Then Else` or `If x Then: Else` executes
- **THEN** execution continues after the If for either value of `x`

#### Scenario: Else after an empty Then
- **WHEN** `If x Then Else …`, `If x Then Else: …`, `If x Then: Else …`, or `If x Then: Else: …`
  executes with `Debug.Print "e"` in the Else branch
- **THEN** it prints `e` only when `x` is False

#### Scenario: Colon-joined statements after Else
- **WHEN** `If x Then Debug.Print "t1": Debug.Print "t2" Else: Debug.Print "e1": Debug.Print "e2"` executes
- **THEN** it prints `t1` and `t2` when `x` is True, or `e1` and `e2` when `x` is False

#### Scenario: A statement on the ElseIf line
- **WHEN** an `ElseIf y Then Debug.Print "ei"` branch is selected
- **THEN** its first statement prints `ei`

#### Scenario: A line number as a branch target
- **WHEN** the selected branch is a bare line number after Then or Else
- **THEN** execution jumps to that line using the rules for `GoTo`

### Requirement: A jump to a closing line SHALL end the block it is in
A line number or label MAY stand on the line that closes a block or opens its next part, a procedure's End included. A
jump to one from inside its construct SHALL end the block it is in as if that block had run to its end, so a loop goes
round, an If, Select Case or With is done, and a procedure returns, as vb6.exe does, native and p-code alike (#2529,
#2561).

#### Scenario: Going round a loop from a labelled Next
- **WHEN** a For loop from 1 to 3 jumps to `Skip: Next` when its counter is 2, and appends the counter otherwise
- **THEN** it appends `13`, and the counter is 4 after the loop

#### Scenario: Jumping to an Else line
- **WHEN** a true If's Then part jumps to `30 Else`
- **THEN** the Else part does not run, and the program goes on after End If

### Requirement: A name and a colon SHALL be a label only at the start of a line
A name followed by a colon SHALL be a line label where nothing but a line number, with no colon of its own, stands before it on
its line, a continued line counting as one. Anywhere else it SHALL be the statement it names, a call or a statement such as
`Reset`, and no jump SHALL reach it. These are
[measured in VB6 SP6](../../../docs/vb6-fidelity-oracle/line-continuations-and-statement-separators.md).

#### Scenario: A call in a Case's line
- **WHEN** execution reaches `Case 1: Foo: Bar`, `Else: Foo: Bar`, `Do: Foo: Bar: Loop` or `z = 1: Foo:`
- **THEN** it calls Foo, and then Bar where there is one

#### Scenario: A label at the start of a line
- **WHEN** a line reads `Foo: Bar` or `10 Foo: Bar`, and `GoTo Foo` runs
- **THEN** execution goes to that line and calls Bar, without calling Foo

#### Scenario: A call on the line that closes a block
- **WHEN** a loop's last line reads `10: Foo: Next` or `: Foo: Next`
- **THEN** each pass calls Foo, and `Next` closes the loop

#### Scenario: A call after Else and a colon
- **WHEN** `If x Then Bar Else: Foo` runs
- **THEN** it calls Bar with no argument when x is True, and Foo alone when it's False
- **AND** so it is after any other statement whose last part can be left out, such as `Print #1, "x";`

#### Scenario: Else and ElseIf as names
- **WHEN** code uses `Else` or `ElseIf`, without brackets, as a value, an argument, an Enum's member or the name in `Dim Else`
- **THEN** it SHALL be a syntax error
- **AND** a member after a dot or an exclamation mark, and a Type's field, SHALL be allowed the name

#### Scenario: A jump to a name that isn't a label
- **WHEN** a procedure has `GoTo Foo`, and `Foo:` stands only after a colon
- **THEN** it raises "Label not defined"

### Requirement: A jump SHALL reach a label in a block that is running
GoTo, and On selector GoTo, SHALL go to a label or line number on any statement of the block they run in, or of one round it, as
[vb6.exe does](../../../docs/vb6-fidelity-oracle/a-label-on-a-closing-or-middle-line-of-a-block.md) (#8047). The blocks inside the
label's own end. Resume with a label SHALL do the same from the statement that raised the error.

#### Scenario: On to the next item
- **WHEN** a loop's body runs `If i = 2 Then GoTo NextOne`, and `NextOne:` stands on a later statement of the body
- **THEN** execution goes on from that statement, and the loop carries on

#### Scenario: Out of an inner loop
- **WHEN** a `GoTo` in an inner loop names a label in the outer loop's body
- **THEN** the inner loop ends, and the outer one carries on from the label

#### Scenario: Resume into the loop that raised the error
- **WHEN** a statement in a loop raises an error, and the procedure's handler runs `Resume NextOne`, with `NextOne:` in that loop's body
- **THEN** the loop carries on from the label, with its counter, enumerator or With object as they were

#### Scenario: Into a block that isn't running
- **WHEN** a jump names a label inside a block it is outside, or a GoSub or On Error GoTo names one inside any block
- **THEN** it SHALL be refused as not supported, naming the label and saying that it is inside a block (#8062)
- **AND** a label that is nowhere in the procedure is "Label not defined"

### Requirement: One Next SHALL close every loop it lists
A Next that lists several counters, `Next j, i`, SHALL close one loop per name, innermost first, exactly as
`Next j` followed by `Next i` does, for For and For Each loops alike, as vb6.exe was measured to (#2393). The
interpreter and the LSP server SHALL both accept it. A list with a name missing, `Next j,` or `Next , i`, SHALL
remain a syntax error.

#### Scenario: Two nested loops closed by one Next
- **WHEN** `For i = 1 To 2` encloses `For j = 1 To 2`, and the inner body appends `i & j`, closed by `Next j, i`
- **THEN** the body sees 11, 12, 21 and 22, and both counters are 3 afterwards

#### Scenario: Exit For leaves only the inner loop
- **WHEN** the inner loop of a pair closed by `Next j, i` runs `Exit For`
- **THEN** the outer loop continues with its next pass

### Requirement: Line continuations preserve name boundaries
A single line continuation between identifier fragments SHALL preserve their name boundary rather than
concatenate them. Multi-word keywords
SHALL continue to accept a continuation between their words.

#### Scenario: A split assignment leaves the declared Long untouched
- **WHEN** `Dim value As Long` is followed by `val _` and `ue = 5` on successive physical lines
- **THEN** `Debug.Print value` prints Long 0, as recorded for `continuation-illegal/split-identifier`

#### Scenario: A multi-word keyword spans physical lines
- **WHEN** `Select _` is followed by `Case n` on the next physical line
- **THEN** the interpreter executes a Select Case statement

### Requirement: A line continuation supplies required whitespace
The interpreter and bundled language server SHALL accept a line continuation where a declaration
needs separating whitespace, even when the next line starts in column 0. [#6603 measurements](https://github.com/hexide-io/HexIDE/issues/6603)

#### Scenario: A Function's return type or a Declare's alias starts in column 0
- **WHEN** a Function header continues from its closing parenthesis to `As Long`, or a Declare header
  continues from its library string to `Alias`, with no indentation on the continued line
- **THEN** the declaration parses and the interpreter can run the code that uses the Function or leaves
  the Declare uncalled

### Requirement: Member access across a line continuation
The interpreter and bundled language server SHALL accept a continuation after a member dot in a read
or call, and after a dictionary bang on its own continued line. Indentation after the continuation
SHALL preserve the access. A bang attached to the receiver name before a continuation SHALL retain its
meaning as a Single type character, as measured in [#5871](https://github.com/hexide-io/HexIDE/issues/5871).

#### Scenario: A Collection member call spans physical lines
- **WHEN** a Collection containing two items receives `c. _` followed by `Add 3` on the next physical line
- **THEN** reading `c.Count` returns 3

#### Scenario: A dictionary selector spans physical lines
- **WHEN** a call reads `c _`, then `! _`, then `k` on successive physical lines
- **THEN** its argument is the Collection item keyed by `"k"`

### Requirement: With-relative counters, call arguments and form controls

Both grammars SHALL accept the With-relative statements measured in
[#6604](https://github.com/hexide-io/HexIDE/issues/6604) and accept indexed and nested member selectors in
a With-relative For counter as specified in [#6804](https://github.com/hexide-io/HexIDE/issues/6804).
The interpreter SHALL resolve each relative reference against the current With target.
Both grammars SHALL also accept a member chain after `Next` for a With-relative counter.

#### Scenario: A record member is the For counter
- **WHEN** `For .X = 1 To 3` is followed by a bare `Next` inside a With block on a record whose `X` is a Long
- **THEN** the counter reads and writes the record's field, and summing `.X` over the loop gives 6

#### Scenario: A With-relative For uses the field's counter type
- **WHEN** execution reaches a With-relative For loop on a record, including inside a nested With
- **THEN** a Byte, Integer, Long, Single, Double, Currency, Date or Variant field is read and written using the rules for
  a plain counter of that type, including p-code's rules for resuming after a header fault
- **AND** a Boolean, String, whole array, object or nested Type field raises the compile error "Type mismatch"

#### Scenario: A With-relative For selects a member of an object
- **WHEN** execution reaches a With-relative For loop targeting an object's property or public field
- **THEN** the interpreter raises "Variable required - can't assign to this expression" on the For line before
  evaluating the bounds, including for a form, control, Collection or project class

#### Scenario: Each Next uses the current index of an array counter
- **WHEN** `For .A(Ix()) = 1 To 3` runs inside a With block on a record with a Long array field
- **THEN** it evaluates `Ix()` once in the header and once at each Next, including the Next that ends the loop
- **AND** each Next reads, steps, stores and tests the element it resolved
- **AND** under On Error Resume Next, a faulting header index enters the body once and a faulting Next index ends the loop

The counter behavior and compile errors were measured in [#6679](https://github.com/hexide-io/HexIDE/issues/6679)
and [#6804](https://github.com/hexide-io/HexIDE/issues/6804).

#### Scenario: An array element uses its declared counter type
- **WHEN** a With-relative counter selects a Byte, Integer, Long, Single, Double, Currency, Date or Variant array element
- **THEN** the element follows the rules for a plain counter of that type, including p-code's header-fault behavior
- **AND** the header and each Next evaluate the index once, including when selecting a field through an indexed record
- **AND** a String, fixed-length String, Boolean, object or whole Type element raises "Type mismatch"

#### Scenario: A counter selects a typed field or uses a bang
- **WHEN** a With-relative counter has a type character
- **THEN** a matching character leaves the counter's behavior unchanged, and a mismatch or a character on a Variant
  field or element raises "Type-declaration character does not match declared data type"
- **AND** an indexed Variant field or a `!` selector raises "Variable required - can't assign to this expression"

#### Scenario: A Next names a member after a With-relative counter
- **WHEN** a With-relative For statement starts and its Next names a member chain
- **THEN** the interpreter checks the final member and its declaring Type without evaluating the name or its indices
- **AND** a different declared member raises "Invalid Next control variable reference" before the header evaluates
- **AND** the original counter is stepped for a matching member or a chain whose declared Type cannot be resolved

The element types, diagnostic messages and named Next behavior were measured in oracle PRs
[#6957](https://github.com/hexide-io/HexIDE/pull/6957) and [#6959](https://github.com/hexide-io/HexIDE/pull/6959).

#### Scenario: A member call passes With-relative arguments
- **WHEN** `With Me` on the measured form runs `.Picture1.Move .Text1.Left, .Text1.Top + 400`
- **THEN** the space after `Move` starts its arguments, and the picture box moves to Left 120 and Top 1600

#### Scenario: A form control is named by a bang selector
- **WHEN** `!Text1.Text = "bang"` runs inside `With Me` on a form, or the form runs `Me!Text1.Text = "bang"`
- **THEN** the bang selector resolves `Text1` through the form's Controls collection and its Text reads back as `"bang"`

#### Scenario: A bang selector indexes a form's control array
- **WHEN** a form's named TextBox array is accessed as `p!Text1(0)` or as `!Text1(0)` inside `With p`
- **THEN** the bang looks up the array through the form's Controls collection and the index selects its TextBox
- **AND** reading or writing `.Top` reaches the element's Single property
- **AND** `!Text1(0) = "a"` inside `With p` sets the element's default Text property to `"a"`

Measured on VB6 SP6, native and p-code. [Oracle measurements](https://github.com/hexide-io/HexIDE/pull/6982)

### Requirement: A direct Type field as a For counter

Both grammars SHALL accept a counter that is a field of a Type at any depth, or a variable, an array's element or a record's field behind its module's name,
the project's, or both, with a bare or a named `Next`, and in the list of a `Next` that ends several loops. The interpreter SHALL step that place. A class
property, class field, control property, constant, Function or Property used as the counter SHALL raise “Variable required - can't assign to this
expression” at the header before evaluating its bounds, and an array, an object, a record, a String and a Boolean “Type mismatch”.

`Next` SHALL name the counter's declaration, a variable or a Type's field, whatever stands in front of it and whatever its index is. Any other SHALL raise
“Invalid Next control variable reference”, and a loop inside another over the same declaration “For control variable already in use”.
[Oracle measurements (#7224)](https://github.com/hexide-io/HexIDE/pull/7224), and [for longer names (#8943)](../../../docs/vb6-fidelity-oracle/for-counters-with-longer-names.md)

#### Scenario: A Long field is the For counter

- **WHEN** the loop runs with `t.n` declared as a Long field and counts from 1 to 3 with a bare `Next` or matching `Next t.n`
- **THEN** the body reads 1, 2 and 3 from `t.n` and the field reads 4 after the loop

#### Scenario: One Next ends a loop over a field and the loop around it
- **WHEN** `For j = 1 To 2: For t.I.K = 1 To 2` runs and both loops end with `Next t.I.K, j`
- **THEN** the body runs four times

#### Scenario: Next names the field in another record
- **GIVEN** `t` and `r` of one Type
- **WHEN** `For t.N = 1 To 2` ends with `Next r.N`
- **THEN** `t.N` counts, and `r.N` keeps its value

#### Scenario: Next names a local with the name of the module's variable
- **WHEN** `For Module2.h = 1 To 2` ends with `Next h` where `h` is a local as well
- **THEN** it raises “Invalid Next control variable reference”

### Requirement: An array element or a field reached through one as a For counter

Both grammars SHALL accept counted `For` loops over an array element or an indexed Type-field path, with
a bare or named `Next`, including a matching type character on a plain array. The interpreter SHALL
step the storage selected by the `For` target. [VB6 SP6 measurements (#7884)](https://github.com/hexide-io/HexIDE/issues/7884)

#### Scenario: A loop counts in an array element or a Type field
- **WHEN** a loop from 1 to 3 counts in `k(1)`, `k(1, 2)`, `c.K(1)`, `a(1).N` or `a(1).K(2)`
- **THEN** the selected storage reads 1, 2 and 3 in the body and 4 after the loop
- **AND** an Integer array may be declared locally or at module scope, dimensioned with `ReDim`, or received `ByRef`
- **AND** a Double element can count 1, 1.5 and 2 with `Step 0.5`, leaving 2.5, and a Variant element counts as a Variant

#### Scenario: The header and Next each resolve the counter once
- **WHEN** the index expression in `For k(i)` changes during the body
- **THEN** `Next` reads, steps, stores and tests the element selected by the current value of `i`
- **AND** p-code evaluates the index once in the header and once at each `Next`, regardless of the index written after `Next`

#### Scenario: An invalid indexed For counter or a different array named by Next
- **WHEN** the interpreter reaches an indexed `For` whose counter is an element of a variable-length String array or an array held in a Variant
- **THEN** it raises “Type mismatch” or “Variable required - can't assign to this expression”, respectively
- **AND** the String array reports “Type mismatch” before checking the subscript, even under `On Error Resume Next`
- **AND** a nested `For` over the same plain array raises “For control variable already in use”
- **AND** a named `Next` that specifies another plain array raises “Invalid Next control variable reference”

#### Scenario: The header or Next selects an out-of-range element
- **WHEN** the header selects an out-of-range subscript
- **THEN** the interpreter raises error 9, and under `On Error GoTo` the handler takes control before the loop body
- **AND** under `On Error Resume Next` the body runs once, and a subscript still out of range at `Next` raises 9 again and exits the loop
- **AND** `Resume` after a fault at `Next` retries `Next` with the handler's changes

#### Scenario: Next retries after an index fault in the header
- **WHEN** an Integer array counter's header faults under `On Error Resume Next` and the body repairs the index
- **THEN** the body runs once, `Next` steps the repaired element, and `Err.Number` stays 9
- **AND** if the body installs a handler and the index faults again at `Next`, the handler can repair the index and `Resume` retries `Next` with the state left by the failed header

#### Scenario: A single Next closes nested loops with array counters
- **WHEN** a `Next` lists the counters of nested counted loops, including elements of plain arrays
- **THEN** it closes each loop in order from inner to outer, checking only the array's name for an indexed counter
- **AND** a comma within a subscript list belongs to that counter

### Requirement: A declaration's type character SHALL be its As clause
A `Dim`, `Private`, `Public` or `Static` declaration, a parameter, or a Property Get written with `%`, `&`, `!`, `#`,
`@` or `$` after its name SHALL declare Integer, Long, Single, Double, Currency or String, as the As clause the
character stands for would, arrays included. A variable or a parameter with an As clause as well SHALL raise VB6's
compile error. A Property Get's As clause SHALL win over its character. These are measured in the oracle entry "A
declaration written with a type character" (#2409).

#### Scenario: A module-level declaration
- **WHEN** a module declares `Dim n%, s$` and stores 7.5 into `n`
- **THEN** the module loads, `s` is an empty String, and `n` is Integer 8

#### Scenario: A parameter's character
- **WHEN** `Sub TakeI(n%)` is called as `TakeI 2.6`
- **THEN** `n` holds Integer 3

### Requirement: Expression execution SHALL guard available stack space
The interpreter SHALL probe available host stack space during expression execution and raise trappable
run-time error 28 (Out of stack space) before a long operator chain overflows the process stack.
Module-level constant-expression validation SHALL also probe available stack space and raise error 28
before its recursive walk overflows.
Declaration collection SHALL skip expression subtrees, which contain no declarations or attributes.
This is a host safety bound, not a claim about VB6's acceptance of long physical or continued lines.

#### Scenario: Resuming after a long operator chain exhausts stack space
- **WHEN** a 10,000-term addition chain executes under `On Error Resume Next`, plain or continued
- **THEN** stack exhaustion raises error 28 and execution continues at the next statement without terminating the host

#### Scenario: A long chain on a conditional-compilation line
- **WHEN** an `#If`, `#ElseIf` or `#Const` expression produces a tree deeper than 300 nodes
- **THEN** an iterative check SHALL refuse it through the existing not-an-expression path before recursive evaluation
- **AND** the IDE-side project runner SHALL report the load failure without terminating the host

#### Scenario: A long chain in a module constant on a small stack
- **WHEN** a module-level `Const` holds a 10,000-term addition chain on a 1 MiB thread stack
- **THEN** its constant-expression validation raises error 28 without terminating the host
- **AND** the IDE-side project runner reports the failure and stops the run

### Requirement: Managed referenced libraries

The interpreter SHALL share one library model for controls and managed classes, carrying a GUID, version,
enums and ICSharpProxy factories. Only known project references SHALL activate class libraries, in project
reference order. `New`, `CreateObject` and the first read of an `As New` variable SHALL call the supplied
class factory for separate instances. The declaration itself SHALL leave the slot at Nothing, following
the [measured As New timing](../../../docs/vb6-fidelity-oracle/as-new.md).

#### Scenario: The runtime lacks a referenced class
- **GIVEN** a project refers to a class from a library the interpreter cannot read, such as `ADODB.Connection`
- **WHEN** an `As New` variable is declared
- **THEN** the declaration succeeds without creating an object
- **WHEN** the program first reads that variable or attempts to construct the class with qualified `New` or `CreateObject`
- **THEN** the interpreter raises an untrappable not-implemented refusal naming the class and [#7120](https://github.com/hexide-io/HexIDE/issues/7120)

#### Scenario: A qualified New has an unmeasured diagnostic
- **WHEN** a qualified `New` names no class and its qualifier is a project module or an in-box library
- **THEN** the interpreter refuses with the expression and cites [#7120](https://github.com/hexide-io/HexIDE/issues/7120) for the unmeasured VB6 diagnostic

#### Scenario: Lazy shared GlobalMultiUse instance
- **GIVEN** a referenced managed library with two GlobalMultiUse classes
- **WHEN** a member of one class is first called
- **THEN** only that class's implicit instance is created
- **AND** subsequent bare and library-qualified calls share its state until Sub Main returns
- **AND** normal return releases implicit instances in reverse creation order within that library
- **AND** End suppresses termination

#### Scenario: Bare member precedence
- **WHEN** a project procedure and referenced GlobalMultiUse classes expose the same bare name
- **THEN** the project procedure wins without creating an implicit library instance
- **AND** otherwise the first reference exposing that member wins ahead of VBA
- **AND** explicit VBA qualification still reaches VBA

#### Scenario: Managed instance lifetime
- **WHEN** an explicit managed instance loses its last runtime reference
- **THEN** its IDisposable host, when supplied, is disposed unless End has ended the run
- **AND** the implicit instance remains held until Sub Main returns

### Requirement: Interpreter parsing uses SLL with an LL fallback
Module, syntax-check, standalone expression and standalone statement parsing SHALL first try SLL prediction with a
bailing error strategy, then retry from the beginning with LL on a cancelled parse or an incomplete standalone entry. Each pass SHALL use
a fresh nesting guard. The LL pass SHALL preserve the entry point's existing error policy: throwing
syntax errors for modules and expressions, and returning null for unparseable standalone statements.

#### Scenario: Long concatenations take the fast path
- **WHEN** a module contains repeated long string concatenations that parse successfully under SLL
- **THEN** the interpreter uses that tree without performing an LL pass

#### Scenario: A declaration is separated from a procedure
- **WHEN** a blank or comment line separates a module-level variable or constant declaration from a procedure
- **THEN** the SLL stage parses the whole separator as part of the module body

#### Scenario: SLL cannot parse an entry
- **WHEN** SLL cancels parsing a module or Immediate-window entry
- **THEN** LL reparses from the first token with a fresh nesting guard and the original error policy

### Requirement: A name off a control's list is 438 through an object

Through an `Object`, a `Control`, a Variant or `As Form`, a name that the control's list in VB6's type library leaves out SHALL raise trappable 438,
whether it's read, stored to or called, and nothing SHALL be stored. That SHALL hold for a name another control has. The Timer's `Left` and `Top`, and
a Menu's `NegotiatePosition` and `Shortcut`, SHALL raise 393 when read and 382 when stored to. A member that the project's own provider adds SHALL still
be found. ([measured](../../../docs/vb6-fidelity-oracle/a-controls-name-and-index-at-run-time.md), #7909)

#### Scenario: A CommandButton is asked for a colour it hasn't got
- **WHEN** a program runs `x = o.ForeColor` or `o.ForeColor = 255`, and `o` is an Object holding a CommandButton
- **THEN** error 438 is raised, and the button looks the same

### Requirement: A control SHALL wait for the handler it has raised before it goes on
Where an event tells of something that the control is about to do, its handler SHALL be through before the control does it, also where the handler waits at a
`MsgBox` or gives up the thread for the debugger. A key or a click that comes meanwhile SHALL wait its turn. This holds for an MSFlexGrid (#9106,
[measured](../../../docs/vb6-fidelity-oracle/in-box-controls-the-msflexgrid.md#keys-at-the-edges-and-clicks-in-every-selectionmode-2026-12-26-9035-make-native-and-p-code-sp6)).

#### Scenario: A program saves a cell in LeaveCell
- **WHEN** a click, a key, or `Row` or `Col` in code leaves a cell of an MSFlexGrid, and `LeaveCell` sets `Text`
- **THEN** the text is in the cell that was left, and `Row` and `Col` are still that cell's
- **AND** it's the same if the handler shows a `MsgBox` first

### Requirement: Turning a Timer off SHALL drop its waiting tick
A Timer that comes due while another handler runs SHALL wait for it, and SHALL NOT raise that `Timer` event if its `Enabled` has been set
to False meanwhile ([#8328](https://github.com/hexide-io/HexIDE/issues/8328),
[measured](../../../docs/vb6-fidelity-oracle/what-a-timer-has-at-run-time.md#a-tick-that-waits-while-the-timer-is-turned-off-2026-12-24-8328-make-native-and-p-code-sp6)).

#### Scenario: A handler turns off a Timer that has come due
- **WHEN** a Timer comes due while a handler runs, and the handler sets `Enabled` to False
- **THEN** no `Timer` event follows, in a later `DoEvents` or after the handler
- **AND** if the handler sets `Enabled` to True again, the next one comes a whole Interval later

#### Scenario: A one-shot Timer with more than one listener
- **WHEN** a Timer's own handler sets its `Enabled` to False, and `WithEvents` variables hold the Timer
- **THEN** each of them still gets that tick
- **AND** a tick dropped while it waited reaches none of them

#### Scenario: A handler changes the Interval of a Timer that has come due
- **WHEN** a Timer comes due while a handler runs, and the handler sets `Interval`, to 0 or to another number
- **THEN** the waiting `Timer` event is raised once the handler ends

### Requirement: Timer runtime member table

The interpreter SHALL resolve Timer members through the measured table rather than shared visual-control
bindings. Enabled, Index, Interval, Name, Parent and Tag SHALL resolve; Interval SHALL read as Long and
Parent SHALL return the owning form. Left and Top SHALL raise 393 on reads and 382 on writes. Measured
absent members SHALL raise trappable 438 when executed, including early-bound accesses translated to runtime,
except early-bound TabIndex and ToolTipText reads SHALL retain the missing-member compile error (#801 review).

TabIndex and ToolTipText reads through Object, Variant or Control references SHALL raise trappable 438.
[The Timer oracle](../../../docs/vb6-fidelity-oracle/what-a-timer-has-at-run-time.md) records the Object route (#3431).

Timer calls to `Refresh`, `ZOrder`, `SetFocus`, `Drag`, `ShowWhatsThis` and `OLEDrag`, and to the hidden `AddItem`,
`RemoveItem` and `Clear`, SHALL raise trappable 438. Late-bound, the wrong number of arguments to a hidden one SHALL
raise 450. `Set` on a Timer's `Container` SHALL raise 438 and leave its owner unchanged. Late-bound, `Set` on
Timer.Parent SHALL raise 383, leaving Parent unchanged, and `Set` on Enabled, Index, Interval, Name or Tag SHALL raise
438. Early-bound, each of those SHALL raise the compile error "Invalid use of property" as the statement runs.
A late-bound `Let` of 5 into Parent SHALL raise 9. A reference to `Form1.Timer1.Parent` SHALL load the default form when
needed and return that same form. HScrollBar and VScrollBar BackColor and ForeColor reads and writes SHALL raise
trappable 438, including parenthesized reads and `Set`. `Set` on a removed Timer's member, or on a removed scroll bar's
colour, SHALL raise 735 ([removal oracle](../../../docs/vb6-fidelity-oracle/controls-add-and-controls-remove.md)).
See the native and p-code measurements in [the Timer oracle](../../../docs/vb6-fidelity-oracle/what-a-timer-has-at-run-time.md),
[oracle PR #7682](https://github.com/hexide-io/HexIDE/pull/7682) and
[oracle PR #7716](https://github.com/hexide-io/HexIDE/pull/7716).

A `Let` of a form into any control's `Parent` SHALL fail before the control's reference is evaluated, so it neither loads
a form nor adds a control. Other unmeasured Timer accesses SHALL refuse
([#7704](https://github.com/hexide-io/HexIDE/issues/7704)).

#### Scenario: Timer size is absent
- **WHEN** code reads Timer1.Width or assigns o.Width with o holding a Timer
- **THEN** error 438 is raised and can be trapped
- **AND** the shared property bindings do not expose Width in the Timer's property listing

#### Scenario: Locals omits unavailable Timer and scroll-bar properties
- **WHEN** the debugger expands a Timer or scroll bar
- **THEN** it SHALL omit the Timer's designer-only Left and Top and members outside its measured runtime table
- **AND** it SHALL omit scroll-bar BackColor and ForeColor

#### Scenario: Timer extender members remain absent
- **WHEN** code reads Timer1.TabIndex or Timer1.ToolTipText under On Error Resume Next
- **THEN** the missing-member compile error is raised rather than swallowed by the handler

#### Scenario: Timer extender reads through Object
- **WHEN** an Object variable holds a Timer and code reads its TabIndex or ToolTipText under On Error Resume Next
- **THEN** Err.Number is 438 and execution continues after the read

#### Scenario: Timer Interval arithmetic
- **WHEN** a Timer with Interval 1000 is read and multiplied by 40
- **THEN** Interval has type Long and the product is 40000

### Requirement: Code-driven RichTextBox document members

A minimal `RichTextLib.RichTextBox` form SHALL run with Text, TextRTF, SelStart, SelLength, SelText,
SelRTF, the measured Sel character formatting properties and SelAlignment backed by the in-tree RTF
model. Its default member SHALL be TextRTF. Unsupported members and RTF conversions SHALL refuse with
HexIDE's not-implemented error rather than return a guessed value. Runtime access to remaining
RichTextBox properties remains outside this slice (#1100); the first input/drawing slice is specified below.
SelColor SHALL read as a Long, and as Null over
two colours. A format set with nothing selected SHALL apply to what is written there next, SHALL raise no event and SHALL NOT appear in TextRTF.

#### Scenario: Format a selection and read RTF
- **WHEN** a program loads the oracle's Arial RTF, replaces `quick` with `slow`, selects `slow`, and applies
  bold, italic, underline, red, Courier New and 14-point formatting
- **THEN** TextRTF and SelRTF reproduce the recorded whole-document and selection RTF byte for byte
- **AND** a mixed character selection reads Null for properties whose values differ

#### Scenario: First and later Text assignments raise events in order
- **WHEN** a running form assigns a RichTextBox's Text, for the first time or a later time in the run
- **THEN** it SHALL run SelChange (0,0), if the selection was another one, before Change, including when SelChange yields at a debugger time slice
- **AND** emptying a box that is empty SHALL raise neither ([measured](../../../docs/vb6-fidelity-oracle/a-richtextboxs-text-from-code.md#events))
- **AND** the statement SHALL wait for both handlers before continuing (#2547; [measured order](../../../docs/vb6-fidelity-oracle/in-box-controls-the-richtextbox.md#change-and-selchange-from-code))

#### Scenario: What a new Text looks like
- **WHEN** a program assigns Text over a formatted text
- **THEN** the new text SHALL have the format of the old text's first letter
- **AND** after the box was emptied by Text or TextRTF it SHALL have the box's own font, in black

#### Scenario: A coloured line does not colour the next
- **WHEN** a program sets SelColor at the end of the text, writes a line and its line break with SelText, and then writes another line there
- **THEN** the other line SHALL have the format of the end of the text, not the colour

#### Scenario: Invalid paragraph alignment preserves the prior value
- **WHEN** a program assigns SelAlignment 3, 4, 100, -1 or Null
- **THEN** error 380 is raised and the existing alignment is kept

### Requirement: RichTextBox saved text

RichTextBox SHALL load any saved TextRTF, whatever program wrote it: it SHALL pass over a word that VB6 doesn't know, drop a group marked `\*` with
such a word, and show the source of a text that VB6 can't read ([measured](../../../docs/vb6-fidelity-oracle/how-a-richtextbox-reads-and-writes-rtf-word-by-word.md), #9089).
TextRTF and SelRTF SHALL give VB6's answer, or refuse with the word that HexIDE can't write yet, and SHALL NOT leave anything out without saying so.
Saving SHALL write the record back byte for byte as long as the text itself wasn't changed. That is not VB6's way, on purpose: VB6 writes the text anew at every save
and loses what the box doesn't hold, such as a letterhead from Word. The designer SHALL NOT offer to change the text until a save can write a changed one. Single-line loading and Text assignment SHALL keep only the first paragraph.
A box with MultiLine False SHALL take the first line
of what code or a paste puts in, but for SelText with nothing but a line's end, which it SHALL put in.

#### Scenario: Run a form with text from an older box
- **WHEN** a form's TextRTF has fonts without `\fcharset`, `\deftab720` and `\plain`, or a header, a style sheet, a table or a picture from Word
- **THEN** the form SHALL run and the box SHALL show the text that VB6 shows
- **AND** where the text has something that HexIDE can't show and write yet, a line in the Immediate window SHALL name the box and what it is, once in a run

#### Scenario: Read a text back that HexIDE can't write
- **WHEN** a program reads TextRTF of a box whose text holds a table
- **THEN** it SHALL refuse, naming `\trowd`, and SHALL NOT give a text without the table

#### Scenario: Save a form whose text HexIDE can't write
- **WHEN** a form is saved after a change that isn't one of the box's text, whether MultiLine is True or False
- **THEN** the companion SHALL hold the same TextRTF record as before, byte for byte
- **AND** where the text stood in the form itself, its new record SHALL hold it as it was

#### Scenario: Save a RichTextBox form
- **WHEN** the recorded RichTextBox form is saved
- **THEN** extents are recomputed and own properties follow the measured order, with TextRTF always written
- **AND** handwritten Locked is ignored; ReadOnly is the persisted spelling
- **AND** TextRTF is a dollar-prefixed companion citation of a four-byte little-endian length and RTF bytes without a terminator

#### Scenario: Save a RichTextBox carrying MouseIcon
- **WHEN** a form is saved with a RichTextBox carrying a MouseIcon line
- **THEN** the saved block SHALL write MouseIcon after TextRTF and before any Font block
- **AND** the companion SHALL carry the MouseIcon record unchanged after the TextRTF record ([oracle PR #6577](https://github.com/hexide-io/HexIDE/pull/6577))

#### Scenario: Re-save a RichTextBox loaded from a form
- **WHEN** a form is saved with a RichTextBox that was loaded from a saved block
- **THEN** the saved block keeps its Enabled line as read, including its absence ([#6384](https://github.com/hexide-io/HexIDE/issues/6384))

#### Scenario: Save a pasted RichTextBox
- **WHEN** a form is saved with a RichTextBox pasted from a copy or cut
- **THEN** the pasted block omits Enabled if the source line reads as `-1`, as measured in cases e2 and e4 ([oracle PR #6625](https://github.com/hexide-io/HexIDE/pull/6625), [oracle PR #6641](https://github.com/hexide-io/HexIDE/pull/6641))
- **AND** the pasted block writes `Enabled = -1 'True` if the source block had no Enabled line, and otherwise writes any other carried Enabled value ([#6384](https://github.com/hexide-io/HexIDE/issues/6384))

#### Scenario: Load single-line text
- **WHEN** a saved RichTextBox has MultiLine False and TextRTF containing several paragraphs
- **THEN** the box holds only the first paragraph, and saving the form writes the record back byte for byte. VB6 writes the first paragraph alone; that loses text nobody
  changed, so it isn't copied
- **AND** assigning Text containing CR LF at runtime also keeps only its first paragraph

### Requirement: RichTextBox designer placement and editing limits

RichTextLib SHALL be offered in Components and its control in the referenced project's toolbox.
Saved own properties SHALL remain unavailable for designer editing until faithfully modelled.
The designer SHALL draw a labelled, view-only placeholder, including for RTF unsupported at runtime.
RTF edits with a nonzero MaxLength SHALL refuse until their truncation semantics are measured.

#### Scenario: Place a RichTextBox
- **WHEN** a developer places a RichTextBox from the toolbox
- **THEN** its form declares RICHTX32.OCX, its size is 1500 by 750 twips, and its RTF contains its own name as text
- **AND** saving the form writes `Enabled = -1 'True` for that box ([#6384](https://github.com/hexide-io/HexIDE/issues/6384))

### Requirement: RichTextBox typing and character drawing

A running RichTextBox SHALL accept typed text over its selection through the RTF model, preserving
character formatting. Enter SHALL insert CR LF and Backspace immediately after CR LF SHALL remove
both characters. Typing and Enter SHALL raise KeyDown, KeyPress, SelChange, Change, KeyUp; Backspace
SHALL raise its KeyPress after SelChange and Change. Saved ReadOnly/MaxLength and protected runs
SHALL constrain real input. Character runs SHALL draw their face, size, colour, bold, italic, underline
and strikethrough. Selection SHALL draw black with white text and hide on focus loss by default.
Paragraph drawing remains outside this input/drawing slice (#1100). A letter outside ASCII SHALL be typed as the machine's code page has it, and one that Windows-1252
hasn't got SHALL refuse (#9072). So SHALL such a letter in a text or an RTF string that code puts in. A text longer than MaxLength, as a form's file can have it, SHALL let letters be taken out.

#### Scenario: Type over formatted text
- **WHEN** a user types a character over a bold selection
- **THEN** that character replaces the selection, retains bold, and moves the caret after it
- **AND** SelChange precedes Change

#### Scenario: Backspace after a paragraph break
- **WHEN** a user presses Backspace immediately after CR LF
- **THEN** both characters are deleted and the edit events precede KeyPress


### Requirement: RichTextBox measured selection and editing shortcuts

RichTextBox SHALL select the clicked caret position after MouseDown, MouseUp and Click. A double-click
SHALL select the word with its trailing space after DblClick. A drag and a Shift+click SHALL extend the selection, by words after a double-click and by paragraphs after a triple one
([measured](../../../docs/vb6-fidelity-oracle/in-box-controls-the-richtextbox.md#selecting-with-the-mouse-letters-outside-ascii-the-clipboard-and-undo-2026-12-26-9047-make-native-and-p-code-sp6), #9047). It SHALL end when the button is up, also where a window in between took the release. Right-click SHALL raise Click.
The platform command shortcuts SHALL select all, insert a tab, copy, cut and paste, align the paragraph
and undo the previous input edit through the RTF model. Bold and underline shortcuts SHALL raise KeyPress
without changing formatting. The control SHALL scroll to keep the caret visible and use the same offset
when hit-testing the mouse. Select all SHALL take the text's hidden end along, so SelLength reads two more than the text.
A copy and a cut SHALL put the text on the clipboard, and its RTF beside it where HexIDE can write that. A paste SHALL put RTF in as SelRTF does ([measured](../../../docs/vb6-fidelity-oracle/a-richtextboxs-text-from-code.md#copying-and-pasting-with-the-looks), #9004):
with its lines' looks and the last line's end, and what's typed behind it SHALL look as it does. Where the RTF can't be read, the text SHALL go in instead. Undo SHALL take back what code did with the selection, and SHALL do nothing after a new Text,
also one that a Change handler has set. A refusal met while handling the keyboard or mouse SHALL reach the running program as
its run-time error, and SHALL NOT leave the input handler, where it would end the IDE.

#### Scenario: A refused key
- **WHEN** the user types a letter that HexIDE can't take on this Windows' code page
- **THEN** the text is unchanged and the program stops on its run-time error
- **AND** the IDE keeps running

#### Scenario: Double-click a word
- **WHEN** the user double-clicks beta in `alpha beta gamma`
- **THEN** DblClick precedes SelChange selecting `beta `

#### Scenario: Copy a line and paste it
- **WHEN** the user copies a centred line with its end and pastes it at the start of another line
- **THEN** it stands there as a line of its own, centred, and the other line stays where it was, below it

#### Scenario: Type over everything
- **WHEN** the text ends with a line's end, and the user presses Ctrl+A and types a letter
- **THEN** the box holds that letter alone

#### Scenario: Undo paragraph alignment
- **WHEN** the user right-aligns, then left-aligns a paragraph, then invokes Undo
- **THEN** the paragraph is right-aligned again and SelChange precedes Change


### Requirement: RichTextBox box drawing

RichTextBox SHALL read saved BackColor in hexadecimal or decimal OLE_COLOR form and use it while
enabled. Disabled text SHALL draw in grey on button face.
Re-enabling SHALL restore the saved background and character colours. BorderStyle 0 SHALL omit the
border; a bordered control SHALL use its saved Appearance for flat or inset edges. Enabled SHALL
support Boolean runtime reads and writes. Appearance and BorderStyle SHALL read their saved/default
values and reject runtime assignments with error 383. Runtime BackColor access, paragraph drawing
and character offsets remain outside this slice (#1100).

#### Scenario: Disable and re-enable coloured text
- **WHEN** a RichTextBox with coloured text and background is disabled
- **THEN** the text is grey and the background is button face
- **AND** re-enabling restores the saved background and the document's character colours

#### Scenario: Runtime border assignment
- **WHEN** a program assigns Appearance or BorderStyle
- **THEN** error 383 is raised and the saved value remains unchanged

### Requirement: RichTextBox measured keyboard selection

RichTextBox SHALL move its caret with the arrows, Home and End to VB6's
[measured places](../../../docs/vb6-fidelity-oracle/in-box-controls-the-richtextbox.md#the-keys-that-move-the-caret-2026-12-27-9077-make-native-and-p-code-sp6),
in wrapped lines too, and SHALL never put it behind the last letter. With Shift they SHALL extend the selection and take a line's end with its line, in the last line the hidden one at
Len(Text)+2. A code selection SHALL initially move its upper end; a keyboard selection SHALL retain its anchor. With Ctrl they SHALL go by words, paragraphs and to the text's ends, with
punctuation runs separate and the apostrophe in `it's` within the word. A word SHALL begin at its first letter, also where that is outside ASCII. Delete and Backspace SHALL take the
selection, or a letter or a line's end, and with Ctrl what is up to the next word's stop from where the selection starts, whatever is selected. A key SHALL go on from where the caret is,
also after a handler has moved it or the box has another width.

#### Scenario: Move without extending selection
- **GIVEN** the caret is at position 9 in the unwrapped keyboard probe
- **WHEN** plain End is pressed
- **THEN** SelStart is 40 and SelLength is 0

#### Scenario: Backspace after the end of the text
- **GIVEN** the caret is behind the last letter
- **WHEN** Right and then Backspace are pressed
- **THEN** the caret stays there for the first, and the second deletes the last letter

#### Scenario: Extend across an empty paragraph
- **GIVEN** the unwrapped 67-character keyboard probe recorded in the RichTextBox oracle
- **WHEN** Shift+Down is pressed three times from position 3
- **THEN** selection is successively 3+41, 3+61 and 3+66

#### Scenario: Select the hidden final break
- **GIVEN** the caret is at position 67 in that probe
- **WHEN** Shift+Right is pressed
- **THEN** SelStart is 67 and SelLength is 2

### Requirement: RichTextBox key events and handlers

RichTextBox SHALL raise KeyDown and KeyUp for every key, at the box first and then at its form with KeyPreview, and KeyPress at the form first ([measured](../../../docs/vb6-fidelity-oracle/in-box-controls-the-richtextbox.md#each-keys-events-keypreview-and-handlers-that-change-something-2026-12-28-9047-9107-make-native-and-p-code-sp6), #9047).
Its form SHALL NOT be told of the keys that the box deals with itself: those that move the caret, delete, or are for the clipboard, Enter and Tab. What the handlers leave in KeyCode SHALL be the key
that is pressed, and 0 none. What they leave in KeyAscii SHALL be typed, also after a key that has already done something. A KeyCode changed into a sign's types nothing, since that depends on the keyboard.
While a box's Change handler runs, the box SHALL NOT raise Change again (#9107).

#### Scenario: Figures only
- **GIVEN** a KeyPress handler that sets KeyAscii to 0 for anything but a figure
- **WHEN** the user types `a1`
- **THEN** the box holds `1`

#### Scenario: A key for the form
- **GIVEN** a form with KeyPreview True and the caret in the box
- **WHEN** the user presses F5 and then Delete
- **THEN** the box's KeyDown and the form's run for F5, in that order, and only the box's for Delete

#### Scenario: Colour the text as it changes
- **GIVEN** a Change handler that selects the first letter and sets SelColor
- **WHEN** the text changes, by code, a key or a paste
- **THEN** the handler runs once, and the first letter has the colour

### Requirement: RichTextBox measured runtime editing limits

RichTextBox SHALL expose Boolean Locked and SelProtected access through its input guards while allowing
code to edit locked or protected text. Mixed protection SHALL read Null. MultiLine and ScrollBars SHALL
read saved/default values and reject runtime assignments with 383. MaxLength SHALL accept the recorded
0, 5 and 20 values, truncate Text to the limit, and drop SelText appended at a full limit. Unmeasured
limit assignments, reduction below existing text, other code selection replacements with a limit,
and RTF assignments with a limit SHALL refuse with the not-implemented error.

#### Scenario: Assign text at a limit of five
- **WHEN** a program sets MaxLength to 5 and assigns Text `1234567890`
- **THEN** Text reads `12345`
- **AND** appending SelText `abc` at its end leaves the text unchanged

#### Scenario: Protect text from real input
- **WHEN** a program locks the box or protects a selected run and the user types over it
- **THEN** key events are raised without changing the text
- **AND** code can still replace the text

### Requirement: Procedure activation storage is reclaimed on exit
The interpreter SHALL reclaim storage allocated by a procedure activation after its scope-exit reference
releases, on normal return, early exit, error unwind and parameter-binding failure. Caller storage aliased
ByRef and persistent Static storage SHALL survive the callee's exit. Freed slot numbers SHALL NOT be reused;
exhausting the slot counter SHALL raise error 7 rather than overwrite live storage. Debugger inspection of
freed storage SHALL report it as out of scope without throwing into the UI.

#### Scenario: Repeated calls
- **WHEN** a procedure with parameters and locals is called repeatedly
- **THEN** completed activations leave no allocated slots of their own behind
- **AND** recursive activations retain their slots until each returns

#### Scenario: A retained debugger frame
- **WHEN** the debugger inspects a frame after its procedure returns
- **THEN** freed locals are absent from Locals and a watch on freed storage is out of scope

### Requirement: An input method types into a ComboBox
A ComboBox with a text SHALL take what an input method composes, as a TextBox does, however the focus came to it: by a key, by a click, by `SetFocus`, or as the form's first control
([measured](../../../docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md#korean-typed-into-a-combobox-and-other-controls-2026-12-29-9219-make-native-sp6-real-keys), #9219).

#### Scenario: Korean in a ComboBox reached by Tab
- **GIVEN** a Korean input method that is switched on
- **WHEN** Tab goes to a ComboBox of Style 0 or 1, and the keys of 가 are typed
- **THEN** its `Text` is 가

### Requirement: ImageCombo collection model

The interpreter SHALL support the internal ImageCombo collection model with one-based integer indices,
string keys, insertion, removal, clearing and held-item renumbering. Item Text SHALL be its default member
and Tag SHALL retain the assigned scalar value's type, except that Empty SHALL become an empty String.
A new item's Tag SHALL be an empty String, and assigning Nothing SHALL preserve Nothing.
Assigning a TextBox to Tag with Set SHALL retain that object,
as [measured for #1092](../../../docs/vb6-fidelity-oracle/in-box-controls-the-imagecombo.md#return-types-tag-and-the-case-of-a-key-2026-10-27). String keys
SHALL compare case-sensitively. Forms carrying MSComctlLib.ImageCombo SHALL refuse at F5 with a message naming #1092 until drawing and input are implemented.
The designer SHALL preserve the original carried block and warn that the control is unsupported.
ImageList binding and the remaining owner members are pending. TextBox Tag assignment without Set remains
refused at the control default-member boundary (#790).
The internal owner SHALL support Text, SelectedItem, Locked and default Indentation for new items.
Selecting an item SHALL copy its Text to the owner; changing that selected item's Text SHALL update the owner.
Removing the selected item or assigning Nothing SHALL clear selection while retaining Text.
Text writes SHALL never select an item. Text writes and selection writes, even unchanged, and selected-item
Text writes SHALL post Change through the event pump, without coalescing or raising Click.
Count and Index SHALL return Long, and item Indentation SHALL return Integer.

#### Scenario: Carried ImageCombo cannot run invisibly
- **WHEN** a form carrying an ImageCombo is started with F5
- **THEN** the loader refuses with a message naming #1092 until drawing and input land

#### Scenario: Insert then remove before a held item
- **WHEN** Alpha and Bravo are added, Charlie is inserted at index 1, and Charlie is removed
- **THEN** the held Bravo item's Index changes from 3 to 2

#### Scenario: Unmeasured collection behavior
- **WHEN** a caller reads an item after Clear
- **THEN** the model refuses with HexIDE's not-implemented error rather than guessing the error number

#### Scenario: Distinct keys differing only in case
- **WHEN** items keyed `abc` and `ABC` are added
- **THEN** each exact key retrieves its own item, and `Abc` raises 35601

#### Scenario: Code changes wait for a yield
- **WHEN** code assigns Text twice to the same value during a running handler
- **THEN** no Change handler runs before the next yield, and DoEvents delivers both queued Changes

#### Scenario: Unknown selection edges refuse
- **WHEN** code assigns Selected = False, selects an item from another owner, writes owner Text while selected, or clears a collection with a selected item
- **THEN** the model refuses with HexIDE's not-implemented error

### Requirement: Control Font references SHALL retain identity and share mutations

For the built-in font-bearing controls with runtime implementations, Font SHALL expose an object whose
TypeName is `Font`, whose default member is Name, and whose Size reads as Currency. `Set X.Font = Y.Font`
SHALL share that reference and propagate supported mutations to every owning control. Independent form
and control fonts SHALL start as distinct references. `Set Font = Nothing` SHALL raise 380 without
replacing the font. Font access on scroll bars, Timer, Shape, Line and Image SHALL raise 438.
`DriveListBox`, `DirListBox` and `FileListBox` SHALL use the same `Font` reference semantics.
Unmeasured object-member conversions and writes SHALL refuse as not implemented.
The Data control is out of scope ([OUT_OF_SCOPE.md](../../../docs/OUT_OF_SCOPE.md)), and a Font's Locals expansion is #7571.

Standalone `New StdFont` and `New stdole.StdFont`, including auto-instancing, SHALL create an ownerless
Font with the initial members and supported assignments measured in [#4781](https://github.com/hexide-io/HexIDE/issues/4781).
It SHALL share the control Font reference and publish later mutations after `Set Text1.Font = f`.
Assignments SHALL also implement the exact successful and error rows measured in
[#4807](https://github.com/hexide-io/HexIDE/issues/4807), including name, size and charset substitutions
and the differing Bold/Weight name results. Failed assignments SHALL preserve every member.
On a font reading exactly as fresh (MS Sans Serif, Size 8.25, Weight 400, Charset 0 and all flags False),
assignments SHALL additionally implement the conversions and exact substitutions measured in
[oracle PR #4943](https://github.com/hexide-io/HexIDE/pull/4943)
([rows](../../../docs/vb6-fidelity-oracle/a-free-standing-stdfonts-values-of-every-type.md)).
Null SHALL raise 13 for every member in that state. Standalone Weight SHALL retain measured 350 and 500 readbacks.
Other values and input types, and other font states beyond the earlier supported rows, SHALL refuse as not implemented,
citing #4926. TypeName retains
the shared object’s `Font` spelling.

#### Scenario: Two controls share one Font

- **WHEN** `Set Text1.Font = Label1.Font` executes, followed by `Label1.Font.Size = 9`
- **THEN** `Text1.FontSize` is 9 and `Text1.Font Is Label1.Font` is True

#### Scenario: A Font cannot be replaced by Nothing

- **WHEN** `Set Label1.Font = Nothing` executes
- **THEN** error 380 is raised and the original Font reference remains assigned

#### Scenario: An Arial Font is changed through a retained reference

- **WHEN** `Set f = Label1.Font` retains an Arial font and `f.Size = 14` executes
- **THEN** `Label1.FontSize` and the Currency `f.Size` read 14.25
- **AND** `Set Text1.Font = Label1.Font` makes Text1 read Arial 14.25 too

#### Scenario: A bare Font leads a member assignment in form code

- **WHEN** form code assigns a member of a bare `Font` and no variable in scope claims the name
- **THEN** the assignment SHALL reach `Me.Font`, as measured in [#6816](https://github.com/hexide-io/HexIDE/issues/6816)

#### Scenario: Assign a name to a form's or control's Font object

- **WHEN** a String is assigned to a form's or control-created `Font.Name` on Windows outside the ListView case below
- **THEN** the Font SHALL publish GDI's realized face, size, charset and weight to all owners, keeping Italic, Underline and Strikethrough, following [#6816](https://github.com/hexide-io/HexIDE/issues/6816) and its [oracle rows](../../../docs/vb6-fidelity-oracle/a-fonts-name-assigned-at-run-time.md)

#### Scenario: Assign a number, Boolean, Date or Empty to Font.Name

- **WHEN** the program assigns a number, Boolean, Date or Empty to a form's or control-created `Font.Name`
- **THEN** the assignment SHALL use the name `CStr` produces in the program's locale and follow the platform's String assignment behavior, as measured on Windows in [#6873](https://github.com/hexide-io/HexIDE/issues/6873)

#### Scenario: Assign Null or Error to Font.Name

- **WHEN** the program assigns Null or an Error value to a form's or control-created `Font.Name`
- **THEN** the assignment SHALL raise 13 and preserve the font, following [#6873](https://github.com/hexide-io/HexIDE/issues/6873)

#### Scenario: Assign Times New Roman to a ListView's Font

- **WHEN** the program assigns `"Times New Roman"` to a ListView's `Font.Name`
- **THEN** the Font SHALL take that name and charset 0, keeping the other members as measured in [#2895](https://github.com/hexide-io/HexIDE/issues/2895)

#### Scenario: Assign a name without the Windows font mapper

- **WHEN** a String assigned to that `Font.Name` off Windows matches a host font family ignoring case
- **THEN** the Font SHALL take the host family's spelling and keep its other members, with the ListView case still taking precedence

#### Scenario: Refuse an unsupported Font.Name assignment

- **WHEN** the program assigns an object, array or other unmeasured input type to that `Font.Name`, or supplies a name off Windows that the host lacks and that has no measured exception
- **THEN** the assignment SHALL refuse citing [#6873](https://github.com/hexide-io/HexIDE/issues/6873)

### Requirement: A literal's sign SHALL be an operator
The interpreter SHALL type numeric literals from their digits before applying a leading sign, and SHALL
apply negation after exponentiation. It SHALL keep exponent signs within the literal token and parse
subtraction without requiring spaces. Negation of `&H8000` or a typed Integer holding -32768 SHALL raise
Overflow (6), following p-code.

#### Scenario: Negation after power
- **WHEN** `-2 ^ 2` or `Const C = -2 ^ 2` is evaluated
- **THEN** the result is Double -4
- **AND** `(-2) ^ 2` is Double 4

#### Scenario: Digits determine the type before negation
- **WHEN** `-32768` or `-2147483648` is evaluated
- **THEN** the result is respectively Long -32768 or Double -2147483648
- **AND** an explicitly typed Integer constant or assignment can hold -32768

#### Scenario: Subtraction without spaces
- **WHEN** `x-1` is evaluated with Integer x holding 5
- **THEN** the result is Integer 4

### Requirement: Err.Source identifies the raising project

A trapped run-time error SHALL report the raising project's Name as Err.Source, without a class
suffix and independently of Title. Err.Raise SHALL retain an explicit source; with no source argument
it SHALL fill an empty Source from the project name and preserve an already set Source. Err.Clear
SHALL empty Source. Error provenance SHALL survive propagation across the managed library boundary.
Native ActiveX DLL activation remains outside the implemented runtime surface.

#### Scenario: A class raises into its caller

- **WHEN** a class in project Probe raises a run-time error trapped by its caller
- **THEN** Err.Source is Probe, even with Title set to Titled App

#### Scenario: A managed library propagates an error

- **WHEN** code in project ProbeDll raises an error into project Probe
- **THEN** the caller's handler sees ProbeDll, or the source explicitly supplied to Err.Raise

#### Scenario: A sourceless Raise follows a manual Source

- **WHEN** Err.Source is Set and Err.Raise 7 supplies no source
- **THEN** Err.Source remains Set

#### Scenario: A facility 0x0A Raise maps to zero

- **WHEN** Err.Number is zero, Err.Description and Err.Source are both `old`, and `Err.Raise &H800A0000` executes
- **THEN** execution continues with Number and HelpContext zero and Description and Source still `old`, as measured in [#5977](https://github.com/hexide-io/HexIDE/issues/5977)

### Requirement: Assignment targets with type characters

The interpreter SHALL resolve an unqualified scalar assignment target with `$`, `%`, `&`, `!`, `#` or `@`
by its bare name. It SHALL check the character against the slot's declared type, raising
"Type-declaration character does not match declared data type" when they disagree, including a Variant.
Without Option Explicit, a first assignment through a character SHALL create a variable of that type.
A For counter, and the name on its Next, written with `%`, `&`, `!`, `#` or `@` SHALL name the variable of the
bare name in the same way, at any scope. These behaviours are measured in the oracle's 2026-10-11 assignment
probes and its 2026-10-27 entry "A For counter written with a type character" (#739).

#### Scenario: A suffixed assignment reaches a declared variable

- **WHEN** a String variable `s` is assigned through `s$ = "x"`
- **THEN** a bare read of `s` returns `"x"`, at module level or locally, with or without Option Explicit

#### Scenario: An implicit suffixed target has the character's type

- **WHEN** an undeclared name is first assigned as `k% = 3` without Option Explicit
- **THEN** a bare read of `k` returns Integer 3

#### Scenario: A counter through its character uses the declared variable

- **WHEN** a variable `c` declared As Long, locally, in the module or as another module's Public, is the counter of
  `For c& = 1 To 2` closed by `Next` or `Next c&`
- **THEN** the body reads 1 and 2 through the bare `c`, and a bare read after the loop returns Long 3

#### Scenario: A counter character the declared type contradicts

- **WHEN** `Dim i As Long` is followed by `For i% = 1 To 2: Next`, or `Dim i As Integer` by `For i = 1 To 2: Next i&`
- **THEN** the statement raises "Type-declaration character does not match declared data type"

### Requirement: Load gives a control-array element the template's live values and the last place in the tab order

`Load` of a control-array element SHALL copy the first element's run-time property values, a TextBox's MaxLength and Locked
included (#807, #7954, [measurements](../../../docs/vb6-fidelity-oracle/control-arrays.md)). The new element SHALL be hidden, and
its TabIndex SHALL be one more than the highest on the form. `Unload` SHALL lower every TabIndex above the element's by one.

#### Scenario: Loading two boxes of an array

- **GIVEN** a form with `Tx(0)` at TabIndex 0 and a button at 1
- **WHEN** a program sets `Tx(0).MaxLength = 7` and runs `Load Tx(1)` and `Load Tx(5)`
- **THEN** both new boxes read MaxLength 7
- **AND** `Tx(1)` and `Tx(5)` read TabIndex 2 and 3
- **AND** after `Unload Tx(1)`, `Tx(5)` reads 2

### Requirement: A library's control SHALL have the members VB6 gives every control

A running control of any library HexIDE knows SHALL answer for `Name`, `Index`, `Tag`, `Parent`, `Left`, `Top`,
`Width`, `Height`, `Visible`, `Container`, `TabIndex`, `ToolTipText`, `WhatsThisHelpID`, `DragMode`, `DragIcon`,
`TabStop`, `CausesValidation`, `HelpContextID`, `Move`, `ZOrder`, `Drag`, `SetFocus` and `Refresh` as VB6's own
controls do, where VB6 gives the control that member (#9011). They SHALL come from one place, before the control's own
members are asked, so that a control added later has them. Which control has which, with the values and errors, is in
[the measurements](../../../docs/vb6-fidelity-oracle/the-members-every-control-has.md). What isn't there yet SHALL be
refused by name: setting a `Container` (#7857) and starting a drag (#9015).

#### Scenario: A grid that fits itself to its form

- **WHEN** `Form_Resize` runs `Grid1.Move 0, 0, ScaleWidth, ScaleHeight`
- **THEN** the MSFlexGrid takes that place, and reads it back in the units of the form's `ScaleMode`

#### Scenario: A member the control lacks

- **WHEN** code asks a ProgressBar for its `TabStop`
- **THEN** it is error 438 through an object, and a missing member where the control is named directly

#### Scenario: The form's file has one of them

- **WHEN** a form was saved with `TabStop = 0`, a `ToolTipText` or a `HelpContextID` on a library's control
- **THEN** the form opens and the program reads what was saved
- **AND** a save of the form writes the line back as it was, where HexIDE can write that control at all

#### Scenario: A grid in a disabled Frame

- **WHEN** a program disables the Frame that a control is in and reads the control's `Enabled`
- **THEN** it reads False, and its own value again once every container it's in is enabled

#### Scenario: The first control in the tab order is a library's

- **WHEN** a form opens on which a ListView has the lowest `TabIndex`
- **THEN** the ListView has the focus, and a ProgressBar in its place leaves it to the next control

### Requirement: Measured intrinsic control minimum sizes

Assignments to an existing intrinsic control's Width and Height SHALL apply the minimum sizes measured in the
oracle's "A control's position at run time" (#1029), after conversion to whole twips. Move SHALL use the same
floors, with the existing whole-twip comparison for ComboBox. For CommandButton, TextBox and Label, the
comparison SHALL round to whole pixels half up, and retain the assigned whole twips when the rounded size
reaches the floor (#4071, oracle PRs #4069 and #4095).
Assigning either dimension SHALL enforce both dimensions on those controls; loaded zero sizes SHALL remain
unchanged until assignment. Negative Width or Height assignments SHALL raise 380, "Invalid property value", without
changing the size, on a form and on every in-box control with a size but a drop-down's Height. On a control the sign SHALL
be judged after rounding to whole twips, half to even, so -0.5 is 0 (#7967); Move with a negative size SHALL raise 5
before changing any position or size.
Other controls retain their existing floor comparison except for the Simple Combo Width rule below. Sizes above a floor SHALL remain unsnapped except for the measured Simple Combo Height rule below. TextBox and CommandButton floors SHALL use only the recorded
font/border combinations, without extrapolating to other fonts. ComboBox Height assignments SHALL raise 383 except for the measured Simple Combo rule below.
A form's Width and Height SHALL be limited to the smallest size measured for its BorderStyle and title-bar boxes before
Resize is raised, so Form_Resize runs once, with the size the form keeps (#7967). An MDI form's smallest size, which is
unmeasured, and the absent Data runtime control remain outside this implementation. An MDI child has smallest sizes of its own (#7839).
The filesystem lists SHALL apply their measured floors. Assigning DriveListBox Height SHALL raise 383
([#164](https://github.com/hexide-io/HexIDE/issues/164)).

Assigning Left or Top or calling Move SHALL enforce both measured floors on a TextBox, CommandButton, CheckBox
or HScrollBar and the width floor on the default Dropdown Combo, even if the position stays the same
([#7911](https://github.com/hexide-io/HexIDE/issues/7911)). The default ComboBox SHALL retain its read-only height.

#### Scenario: A saved narrow TextBox moves on a Pixel form

- **GIVEN** a Pixel form with a TextBox saved at Left 8 and Width 81 twips
- **THEN** its initial Width reads 5.4 pixels
- **WHEN** Left is assigned 10.5 pixels
- **THEN** the Width reads 10 pixels
- **WHEN** the form switches to Twips
- **THEN** the TextBox reads Left 158 and Width 150

#### Scenario: The default TextBox is assigned a tiny size

- **WHEN** a TextBox in MS Sans Serif 8.25 with its default border receives Width 7 and Height 7 on a twips form
- **THEN** it reads Width 150 and Height 285, including through Move

#### Scenario: A recorded font or border changes the minimum

- **WHEN** a TextBox in Arial 14.25 with its default border receives Width 7 and Height 7
- **THEN** it reads 240 and 450
- **WHEN** a TextBox in MS Sans Serif 8.25 with BorderStyle 0 receives those sizes
- **THEN** it reads 75 and 195
- **WHEN** a CommandButton receives those sizes in MS Sans Serif 8.25 or Arial 14.25
- **THEN** it reads 75 × 195 or 120 × 330 respectively

#### Scenario: A CommandButton reaches its minimum after pixel rounding

- **WHEN** a default CommandButton receives Width 67, then 68, and Height 187, then 188
- **THEN** those reads are 75, 68, 195 and 188 twips respectively
- **WHEN** a CommandButton in MS Sans Serif 24 pt receives Width 0 and Height 0
- **THEN** it reads 240 × 555 twips, the measured 16 × 37 pixels at 96 dpi

#### Scenario: Other existing controls receive tiny sizes

- **WHEN** Width 7 and Height 7 are assigned to a CheckBox or OptionButton, a ListBox, either scroll bar,
  or a Frame, PictureBox, Image, Shape or Label
- **THEN** their sizes read 75 × 195, 135 × 255, 30 × 30, or 15 × 15 respectively
- **WHEN** a Dropdown Combo or Dropdown List is assigned Width 7 or Height 7
- **THEN** its Width reads 390, and the Height assignment raises 383

#### Scenario: A filesystem list receives a tiny size

- **WHEN** Width 7 and Height 7 are assigned to a DriveListBox, DirListBox or FileListBox
- **THEN** the DriveListBox's Width reads 270 and setting Height raises 383
- **AND** the DirListBox and FileListBox read 135 × 315 and 105 × 90 twips respectively

### Requirement: A program's current folders

On Windows, each run SHALL keep a current drive and a folder for each drive, with the process working
directory untouched. A saved project starts in its own folder, and other drives start at their roots.
`ChDir` SHALL update the resolved drive's folder and `ChDrive` SHALL select a drive. `CurDir` and relative
file paths SHALL use the selected drive's folder. A drive argument to `CurDir` SHALL read that drive's folder.

#### Scenario: A program changes the folder on another drive

- **GIVEN** the program starts in the project folder on C
- **WHEN** it runs `ChDir "Q:\sub"`
- **THEN** `CurDir` still reads the project folder and `CurDir("Q")` reads `Q:\sub`
- **WHEN** it runs `ChDrive "Q"`
- **THEN** a relative path resolves from `Q:\sub`, as measured in [#6424](https://github.com/hexide-io/HexIDE/issues/6424) (`chdrive-chdir-and-curdir-on-two-drives.md` in the fidelity oracle)

### Requirement: File copies, Null paths and folder paths ending in a backslash

The interpreter SHALL apply the filesystem behavior measured in [#8005](https://github.com/hexide-io/HexIDE/issues/8005).
`FileCopy` SHALL preserve the source file's last-write time. `Kill`, `MkDir`, `RmDir`, `ChDir`,
`ChDrive`, `SetAttr`, `FileCopy`, `Name` and `FileDateTime` SHALL raise error 94 for Null in a path
argument. `Kill` SHALL raise error 13 when its argument is Empty.
A path SHALL end at its first NUL. Whatever the file system refuses SHALL be an error that `On Error` can catch, and a file's length SHALL be a Long's low 32 bits
([measured](../../../docs/vb6-fidelity-oracle/filesystem.md)).

#### Scenario: A folder that may not be listed

- **WHEN** `Dir` is given a pattern or a name in such a folder
- **THEN** it raises error 52, and the program goes on under `On Error Resume Next`

#### Scenario: A path from a buffer

- **WHEN** `Open`, `Kill` or `FileLen` receives `"a.txt" & String$(200, 0)`
- **THEN** it means `a.txt`

#### Scenario: A copy preserves its date

- **WHEN** `FileCopy` copies a file to a new or existing file, including a copy from a read-only source
- **THEN** `FileDateTime` of the destination equals `FileDateTime` of the source

#### Scenario: A folder path ends in a backslash

- **GIVEN** an existing folder `u`
- **WHEN** `FileCopy` receives `"u\"` as either path
- **THEN** it raises error 76
- **WHEN** `FileLen` or `FileDateTime` receives `"u\"`
- **THEN** it raises error 53
- **WHEN** `Name` renames a folder and its new name ends in a backslash
- **THEN** the folder is renamed to that name

### Requirement: Placed filesystem list controls

A running form SHALL create the placed filesystem list controls before Form_Load. DirListBox and FileListBox
SHALL start in the program's current folder without raising change events. On Windows, DriveListBox SHALL list
lowercase drive letters with their volume labels where present. On other platforms its list SHALL be empty,
its Drive SHALL read an empty string, and setting Drive SHALL raise 68. The measured cases are in
[the filesystem controls at run time](../../../docs/vb6-fidelity-oracle/the-filesystem-controls-at-run-time.md),
[the DriveListBox with a second drive](../../../docs/vb6-fidelity-oracle/the-drivelistbox-with-a-second-drive.md) and
[the chain at run time](../../../docs/vb6-fidelity-oracle/the-filesystem-controls-in-vb6s-designer.md#the-chain-at-run-time)
([#164](https://github.com/hexide-io/HexIDE/issues/164)).

#### Scenario: A drive changes

- **WHEN** setting Drive or ListIndex changes the selection
- **THEN** Change runs with the new Drive, and both CurDir and the DirListBox's Path are preserved until the program changes them

#### Scenario: A program assigns the selected drive to a DirListBox

- **WHEN** the program assigns `Dir1.Path = Drive1.Drive`
- **THEN** HexIDE uses the program's remembered folder for the selected drive ([#6424](https://github.com/hexide-io/HexIDE/issues/6424))

#### Scenario: A program assigns a directory

- **WHEN** the program assigns a different valid Path to a DirListBox
- **THEN** the list contains the new folder's children and negative List indexes read the current folder and its ancestors
- **AND** Change runs with the new Path and ListIndex −1

#### Scenario: A program assigns a filename with a folder and pattern

- **WHEN** FileName assigns a valid folder and a different wildcard or semicolon pattern
- **THEN** a relative folder resolves from the FileListBox's Path
- **AND** the folder, the pattern, the list and any selection are in place before PathChange runs, and PatternChange follows it

#### Scenario: A program assigns a folder to FileName

- **WHEN** FileName names an existing folder
- **THEN** Path changes to that folder and Pattern is preserved

#### Scenario: A program assigns a file to FileName

- **WHEN** FileName names an existing file
- **THEN** Pattern takes its assigned name and the file is selected if it is listed

#### Scenario: A program assigns a blank or invalid FileName or Pattern

The FileListBox SHALL validate assignments before changing its path, pattern, list or selection
([#8002](https://github.com/hexide-io/HexIDE/issues/8002)).

- **WHEN** either property is assigned only spaces or an empty string
- **THEN** the list and selection stay as they are and no event runs
- **WHEN** FileName names a missing file, folder or drive
- **THEN** it raises 53, 76 or 68 respectively and preserves the previous state
- **WHEN** Pattern contains a path separator or colon, has 260 or more characters after trimming trailing spaces, or has an empty mask after a semicolon
- **THEN** it raises 380 and preserves the previous state

#### Scenario: Assign a file in the current folder

- **WHEN** code sets FileName to an existing file by name or full path
- **THEN** PatternChange SHALL run before DblClick, with no Click
- **AND** a wildcard SHALL raise only PatternChange, and an empty name or the current folder SHALL raise no event ([#9119](https://github.com/hexide-io/HexIDE/issues/9119))

#### Scenario: The lists order their names

- **WHEN** a DirListBox or FileListBox lists names holding symbols, digits and letters
- **THEN** both use the order a Sorted ListBox keeps ([the order a Sorted ListBox keeps](../../../docs/vb6-fidelity-oracle/the-order-a-sorted-listbox-or-combobox-keeps.md)),
  as measured for these two lists in [#164](https://github.com/hexide-io/HexIDE/issues/164): on Windows, `ab` before `a-c`, and `_u` and `~t` before `10`

### Requirement: Simple Combo Height uses measured font metrics

A Simple Combo SHALL use only the seven plain font/size metrics measured at 96 dpi in
[the #1655 oracle](../../../docs/vb6-fidelity-oracle/a-simple-combos-height-by-font.md) to snap loaded and
assigned Height. Its edit box and list rows SHALL use the recorded heights; its list SHALL hide when no row fits.
The next designer save SHALL write the snapped Height. Other fonts, bold/italic faces and dropdown styles
SHALL retain existing behaviour, without inferring metrics for another dpi.

#### Scenario: Snapping a loaded Simple Combo

- **WHEN** a Simple Combo in one of the seven measured fonts, with normal weight and no italic face, loads Height H
- **THEN** in pixels, with recorded edit height E and row height R, `n = floor((H - E - 4) / R)` and Height is E
  when n is zero or less, otherwise `E + 4 + R * n`
- **AND** the runtime and designer use the same rule; applying it in the designer to all seven fonts is the decision
  recorded in #1655, whose designer measurement covers MS Sans Serif 8.25

#### Scenario: Assigning a Height in a measured font

- **WHEN** a runtime Height assignment is at least `E + 4 + R` pixels
- **THEN** it snaps by the load rule without error
- **WHEN** an assignment is below E
- **THEN** Height remains unchanged without error
- **WHEN** an assignment is in the unmeasured interval from E to one row
- **THEN** it retains error 383

#### Scenario: Loading and saving a default Simple Combo

- **WHEN** a Simple Combo in MS Sans Serif 8.25 is loaded with saved Height 1500 twips
- **THEN** its designer and runtime Height read 1350, and the next designer save writes Height 1350

#### Scenario: Assigning a measured Height

- **WHEN** a Simple Combo in Arial 12 receives Height 1500, then Height 300, then Height 0
- **THEN** its Height reads 1260 after each assignment, without error

### Requirement: Simple Combo Width uses a rounded-pixel minimum

A 3D Simple Combo directly on a twips form in default MS Sans Serif 8.25 SHALL widen to 390 twips when its
nonnegative Width, after conversion to whole twips, rounds to fewer than 26 pixels at 15 twips per pixel.
This applies to the last readable Width loaded from the form and to direct Width assignments. The reader
SHALL convert a fractional line to Single and round half to even before applying the minimum. If the result
rounds to at least 26 pixels, the converted whole twips SHALL be kept. Saving SHALL write a widened Width as
390 twips; a loaded Width the minimum leaves SHALL keep its source line until edited, as any fractional position
does ([serialization-round-trip](../serialization-round-trip/spec.md)). Move, other styles, borders, fonts and containers SHALL keep
their existing width handling. [#6665](https://github.com/hexide-io/HexIDE/issues/6665),
[oracle PR #7663](https://github.com/hexide-io/HexIDE/pull/7663), [oracle PR #7682](https://github.com/hexide-io/HexIDE/pull/7682).

#### Scenario: Simple Combo Width at the rounded minimum

- **WHEN** a qualifying Simple Combo loads Width 382 twips or receives that width from a direct assignment
- **THEN** its Width becomes 390 twips
- **WHEN** the width loaded or assigned is 383 twips
- **THEN** its Width is 383 twips

#### Scenario: A fractional Simple Combo width rounds before the minimum

- **WHEN** a qualifying Simple Combo loads Width 382.4 twips
- **THEN** it loads and saves Width 390
- **WHEN** it loads Width 382.6 twips
- **THEN** it loads Width 383 and saves its line as written, `Width = 382.6`

### Requirement: Loaded ListBox Height fits whole rows

A plain or checkbox ListBox directly on a form SHALL load and save its recorded Height according to the
whole-row rule measured in VB6 SP6's IDE in [#6227](https://github.com/hexide-io/HexIDE/issues/6227)
and [#6493](https://github.com/hexide-io/HexIDE/issues/6493). The rule applies to whole-twip heights
of 120 or more with IntegralHeight enabled, 3D Appearance, zero Columns and MultiSelect, and a known
font metric at normal weight without italics.
With `Columns = 2`, the same rule SHALL apply only in MS Sans Serif 8.25 with the other conditions above
([#6665](https://github.com/hexide-io/HexIDE/issues/6665), [oracle PR #6664](https://github.com/hexide-io/HexIDE/pull/6664)).
For a regular ListBox with zero Columns, `MultiSelect = 1` or `2` SHALL also use this rule on a twips form
in default MS Sans Serif 8.25 with IntegralHeight enabled and 3D Appearance
([#6665](https://github.com/hexide-io/HexIDE/issues/6665), [oracle PR #7663](https://github.com/hexide-io/HexIDE/pull/7663)).
In that same plain-list shape, with MultiSelect 0, 1 or 2, the reader SHALL convert the last readable
fractional Height to Single and round half to even before applying the whole-row rule. Saving SHALL write
a Height the rule changed in whole twips, and SHALL keep the source line of one it left until edited
([oracle PR #7682](https://github.com/hexide-io/HexIDE/pull/7682)). Other shapes SHALL fit whole rows for a
whole-twip line and, on a form that declares one known scale, for a fractional one too, once it's whole twips
([#7707](https://github.com/hexide-io/HexIDE/issues/7707), [oracle PR #7749](https://github.com/hexide-io/HexIDE/pull/7749)).
The known metrics include Small Fonts 6.75, 5.25 and 3.75 and Times New Roman 18 for a supplied Height
([#6540](https://github.com/hexide-io/HexIDE/issues/6540), [oracle](../../../docs/vb6-fidelity-oracle/a-checkbox-listboxs-row-height.md)).

#### Scenario: The rounded height does not fit whole rows

- **WHEN** a qualifying plain ListBox loads a Height whose nearest whole pixel count (15 twips per pixel),
  less four border pixels, does not fit a whole number of rows of at least one
- **THEN** the loaded height is four pixels plus the whole rows that fit, with a minimum of one row
- **AND** `Form_Load` reads that height and the next save writes it, as with 765 twips becoming 645 in MS Sans Serif 8.25

#### Scenario: A two-column ListBox fits whole rows

- **WHEN** a qualifying ListBox in MS Sans Serif 8.25 with `Columns = 2` loads Width 114 and Height 1000 twips
- **THEN** `Form_Load` reads Height 840 and the next save writes Height 840

#### Scenario: A MultiSelect ListBox fits whole rows

- **WHEN** a qualifying ListBox with `MultiSelect = 1` or `2` loads Height 1100 twips
- **THEN** `Form_Load` reads Height 1035 and the next save writes Height 1035

#### Scenario: A fractional ListBox height rounds before fitting whole rows

- **WHEN** a qualifying plain ListBox in the default font with `MultiSelect = 0`, `1` or `2` loads Height 1000.5 twips
- **THEN** it loads and saves Height 840
- **WHEN** it loads Height 652.5 twips
- **THEN** it loads Height 652 and saves its line as written, `Height = 652.5`

#### Scenario: A checkbox list fits the whole rows it can hold

- **WHEN** a qualifying checkbox ListBox loads a Height that does not fit exactly one or more whole rows
- **THEN** the loaded height is four border pixels plus the whole rows that fit, each two pixels taller than the plain row with a minimum row height of 13 pixels
- **AND** a height too small for one row becomes the four-pixel border
- **AND** `Form_Load` reads that height and the next save writes it, as with 765 twips becoming 735 and 120 becoming 60 in MS Sans Serif 8.25

#### Scenario: The rounded height fits whole rows

- **WHEN** the rounded height less four border pixels fits exactly one or more whole rows
- **THEN** `Form_Load` reads the original twips and the next save writes those exact twips, as with 254 in MS Sans Serif 8.25

### Requirement: Loaded ListBox Width keeps VB6's narrowest width

A ListBox directly on a `VB.Form`, with IntegralHeight enabled and a readable nonnegative whole-twip Width,
SHALL load and save at the measured minimum when its Width rounds to fewer whole pixels at 15 twips per pixel.
Matching or exceeding the minimum preserves the original twips. At normal weight without italics, the measured
3D/flat minimums in pixels are 9/7 for MS Sans Serif 8.25. The measured 3D minimums for the other fonts are
11 for Arial 12, 12 for MS Sans Serif 12, 9 for Small Fonts 6.75, and 14 for Times New Roman 18.
For MS Sans Serif 8.25 with a 3D border the rule covers plain and checkbox lists, including Columns, MultiSelect
and Sorted. Otherwise it covers plain lists with Style 0 and zero Columns, MultiSelect and Sorted. The rule is independent
of whether the file supplies Height. [#6649](https://github.com/hexide-io/HexIDE/issues/6649),
[oracle PR #6664](https://github.com/hexide-io/HexIDE/pull/6664).

#### Scenario: A narrow ListBox widens on load

- **WHEN** a qualifying 3D ListBox in MS Sans Serif 8.25 loads Width 114 twips
- **THEN** the designer and `Form_Load` see a width of 9 pixels and the next save writes Width 135 twips

#### Scenario: A ListBox keeps the original twips at the rounded minimum

- **WHEN** the same kind of ListBox loads Width 128 twips, which rounds to 9 pixels
- **THEN** `Form_Load` reads Width 128 in twips and the next save writes Width 128

### Requirement: A ListBox's Height set in code SHALL fit whole rows
With IntegralHeight enabled, a ListBox SHALL fit the Height that code sets, through the property or through Move, as it fits a loaded one: a height that holds
whole rows between its borders is kept, and any other becomes the borders and the rows that fit, at least one, or none in a checkbox list. The two borders are four
pixels, or two with a flat Appearance. A new font SHALL fit the height again to its own rows. In a font whose rows aren't measured, and with IntegralHeight False, the
height SHALL stay as it was set (measured, native and p-code, #8897).

#### Scenario: A height set in code
- **WHEN** `List1.Height = 1000` runs on a plain list in MS Sans Serif 8.25
- **THEN** List1.Height reads 840 at once
- **AND** after `List1.FontSize = 12` it reads 660

### Requirement: Loaded FileListBox Height fits whole rows

A 3D FileListBox directly on a `VB.Form`, in MS Sans Serif 8.25 at normal weight without italics,
SHALL round a readable whole-twip Height to the nearest pixel and fit six border pixels plus the whole
13-pixel rows. It keeps the original twips if fewer than two rows fit or the rounded height already fits
whole rows. The rule applies across ScaleModes because the control size in the file is in twips (oracle PR #6648).

#### Scenario: A FileListBox height snaps on load

- **WHEN** a qualifying FileListBox loads Height 1000 twips
- **THEN** the designer and runtime use a height of 58 pixels and the next save writes Height 870 twips
  ([#6700](https://github.com/hexide-io/HexIDE/issues/6700), [oracle PR #6698](https://github.com/hexide-io/HexIDE/pull/6698), [oracle PR #6664](https://github.com/hexide-io/HexIDE/pull/6664))

#### Scenario: A FileListBox height already fits whole rows

- **WHEN** a qualifying FileListBox loads Height 870 twips, which fits four rows and the border
- **THEN** the loaded height and the next save keep that value

### Requirement: Object array stores SHALL distinguish declarations from Variant values
A Function returning Object(), Collection() or a project class array SHALL accept an array of objects through a
Variant without inspecting the elements' classes. A Variant array such as `Array(1, 2)` SHALL raise error 13 at the
return store, leaving the caller's target unchanged. Direct assignments from a named array with a different declared
element type SHALL raise "Can't assign to array" as the statement executes, for returns and dynamic array variables.
These rules are measured on vb6.exe SP6, native and p-code (#999).

#### Scenario: A Variant array stored into an object array return
- **WHEN** a Function declared `As Object()` or `As Collection()` executes `F = Array(1, 2)`
- **THEN** the store raises error 13 and a caller's Empty target stays Empty

#### Scenario: Object is not a wildcard for a named array
- **WHEN** a Function declared `As Object()` stores a named Collection() or Class1() array into its return name
- **THEN** the interpreter raises "Can't assign to array"

#### Scenario: A Variant bypasses the class compatibility check
- **WHEN** a Function declared `As Class1()` stores a Variant holding an Object() whose first element is a Collection
- **THEN** the call succeeds and the returned first element has TypeName "Collection"
- **AND** assigning that element with Set into a variable declared `As Class1` raises error 13

### Requirement: The Screen object SHALL answer as VB6's does
`Screen` SHALL be a program global. Its size SHALL be the primary screen in twips, 15 to a device-independent pixel.
`MousePointer` SHALL convert as a control's does, and every form SHALL show it while it is not 0. `ActiveForm` and
`ActiveControl` SHALL be Nothing, with no error, when no form is active. A member a program cannot write SHALL raise
382 or 383, naming it.

Measured on vb6.exe, native and p-code (`docs/vb6-fidelity-oracle/the-screen-object.md`, #2431).

#### Scenario: Centring a form on the screen
- **WHEN** a program reads `Screen.Width` on a screen 1024 device-independent pixels wide
- **THEN** it SHALL read the Single 15360

#### Scenario: The hourglass over a form
- **WHEN** a program sets `Screen.MousePointer = vbHourglass` while a form is shown
- **THEN** the form and every control on it SHALL show the hourglass, until the program sets it to 0

#### Scenario: No form active
- **WHEN** a program that has not activated any form reads `Screen.ActiveForm` or `Screen.ActiveControl`
- **THEN** it SHALL read Nothing, and raise no error

#### Scenario: The active form hides
- **WHEN** the active form hides while another previously active form is still shown
- **THEN** Screen.ActiveForm SHALL name the most recently active form still shown
- **AND** Screen.ActiveControl SHALL return that form's remembered ActiveControl

#### Scenario: The last visible form hides
- **WHEN** the last visible form hides
- **THEN** Screen.ActiveForm SHALL retain that form and Screen.ActiveControl SHALL retain its remembered control

Measured in [a form's own ActiveControl](../../../docs/vb6-fidelity-oracle/a-forms-own-activecontrol.md)
(#2437); the choice among several shown forms follows [#3920](https://github.com/hexide-io/HexIDE/issues/3920).

#### Scenario: Form visibility follows Show and Hide
- **WHEN** a form's Visible property is set to False or True
- **THEN** it SHALL follow Hide or Show respectively, including the active form's control focus and activation transition

#### Scenario: A control on a loaded or hidden form
- **WHEN** a program reads a windowed control's Visible on a form that is not shown
- **THEN** it SHALL read False, using the form view's IsShown on desktop and hosted forms
- **WHEN** the form is shown
- **THEN** the control SHALL read its own visibility value, subject to the measured rule for containers below
- **AND** a Label, Image, Shape, Line or menu SHALL keep reading its own value through Load, Show and Hide
- **AND** a UserControl, windowless or not, SHALL read as a windowed control does
- **AND** the setter SHALL still store the control's own visibility value

Measured button, Line, ProgressBar and loaded button-array rows: [#4829](https://github.com/hexide-io/HexIDE/issues/4829). Label, Image, Shape, menu and UserControl rows: `docs/vb6-fidelity-oracle/visible-before-a-form-is-shown.md`.
Immediate reads after setting Visible on a hidden form remain unmeasured.

#### Scenario: A control inside a hidden container
- **WHEN** a program reads Visible on a control with a window, VB6's own or a library's, on a shown form
- **THEN** it SHALL read False if any containing Frame, PictureBox, SSTab or Toolbar has its own Visible set to False
- **AND** showing a container SHALL expose the child's own visibility again once every container it's in is visible
- **AND** Label, Image, Shape and Line SHALL keep their own visibility values

The ordinary-form rows were measured immediately after assignment and after DoEvents in [oracle PR #7244](https://github.com/hexide-io/HexIDE/pull/7244).
The TextBox read inside an aligned PictureBox on an MDI form was also measured in [oracle PR #7241](https://github.com/hexide-io/HexIDE/pull/7241).
Thirty controls in four kinds of container followed in [#9011](../../../docs/vb6-fidelity-oracle/the-members-every-control-has.md).
A UserControl and an OLE container keep their existing reads pending measurements ([#7243](https://github.com/hexide-io/HexIDE/issues/7243)).

#### Scenario: The active form unloads with another form shown
- **WHEN** the active form unloads while a previously active form remains shown
- **THEN** that remaining form SHALL receive Activate and its remembered control SHALL receive GotFocus
- **AND** the unloaded form SHALL receive neither LostFocus nor Deactivate

#### Scenario: The last visible form is shown again
- **WHEN** the last visible form is hidden and then shown again
- **THEN** it SHALL retain its own control focus and Screen readings without Activate, GotFocus or Resize

Measured in [the active form hidden by Visible](../../../docs/vb6-fidelity-oracle/a-forms-resize-activate-and-deactivate.md)
(#3936), and run 1 of that page for Unload. Unload of the last visible form is unchanged.

#### Scenario: A write to a member a program cannot write
- **WHEN** a program writes `s.Width = 100` through `Set s = Screen`
- **THEN** the interpreter SHALL raise 382, "'Width' property cannot be set at run time"

#### Scenario: Reading the screen's font families
- **WHEN** a program reads `Screen.FontCount` or `Screen.Fonts(i)`
- **THEN** the runtime SHALL use one list per display, in `EnumFontFamiliesW` callback order from the screen DC with a null family name on Windows and in Avalonia's font family order elsewhere
- **AND** `Screen.FontCount` SHALL give the count and `Screen.Fonts(i)` SHALL give the zero-based entry, or an empty string past either end

Windows enumeration measured in [#6818](https://github.com/hexide-io/HexIDE/issues/6818) and [the oracle](../../../docs/vb6-fidelity-oracle/the-screen-object.md#which-fonts-screenfonts-lists-and-in-what-order-2026-12-12-6818-make-native-and-p-code-sp6).

### Requirement: Properties SHALL be read by name
A Property Get SHALL be read by its name as a Function is: a standard module's by bare name, call syntax or module
qualifier, a private one only inside its module, and a class's or form's own by bare name inside it as implicit Me, before
a standard module's of the same name. Arguments SHALL bind to declared parameters, or index a parameterless getter's
Variant result. A Get named as a statement, `PG`, `Call PG` or `PG 5`, SHALL raise "Invalid use of property" when executed
(#977).

#### Scenario: Reading a public scalar getter from another module
- **GIVEN** Module2 declares a public Property Get PG() As Long
- **WHEN** another module reads PG, PG() or Module2.PG
- **THEN** each read executes the getter and returns a Long

#### Scenario: Indexing a Variant array returned by a getter
- **GIVEN** PV is a parameterless getter returning Array(1, 2, 3)
- **WHEN** the program reads PV(1) and PV()(2)
- **THEN** the results are 2 and 3 respectively

#### Scenario: A class's own property before a standard module's
- **GIVEN** Class1 and Module2 each declare a Property Get and Let PG, Module2's Public
- **WHEN** Class1's code reads PG and assigns PG = 9
- **THEN** Class1's own Get and Let run, and Module2's do not

### Requirement: Assigning to a property by name SHALL run its Let or Set
An assignment to a property's name SHALL run its Let, or with Set its Set, resolved as a read is, and a property with a
Let and no Get SHALL be assigned to. With no Let, a scalar property SHALL raise "Can't assign to read-only property", an
object Get returning Nothing SHALL raise 91, and one returning a live object SHALL pass the value to its default member
(#4694, #7567). Set with no Set SHALL raise "Invalid use of property" (#977).

#### Scenario: Assigning a scalar property
- **GIVEN** Module2 declares Property Get PG() As Long and Property Let PG(v As Long)
- **WHEN** another module executes PG = 5 or Module2.PG = 7
- **THEN** the Let accessor receives the assigned value
- **AND** PG = "x" raises runtime error 13

#### Scenario: Assigning an indexed property
- **GIVEN** PI declares a Get taking i As Long and a Let taking i As Long and v As Long
- **WHEN** PI(3) = 100 executes
- **THEN** Let receives i = 3 and v = 100

#### Scenario: Assigning an object property
- **GIVEN** PO declares a Collection getter and setter
- **WHEN** Set PO = New Collection executes, followed by PO.Add 1
- **THEN** PO.Count is 1

#### Scenario: A property with no Get
- **GIVEN** Module2 declares only Property Let PW
- **WHEN** another module executes PW = 5 or Module2.PW = 6
- **THEN** the Let receives each value

### Requirement: Indexed class property stores
The interpreter SHALL dispatch an indexed class property assignment to Let or, for Set, to Set with the
indexes first and the assigned value last, using the procedure parameter binder. Indexed Get SHALL receive
its indexes through that binder. The measured cases are recorded in [#177](https://github.com/hexide-io/HexIDE/issues/177)
(native and p-code, oracle PR #4042). Accessor signature consistency is a binding diagnostic and is not checked.

#### Scenario: Indexed class value and reference stores
- **GIVEN** CItem exposes Get Item(i As Long) As Variant, Let Item(i As Long, v As Variant), and Set Item(i As Long, v As Object)
- **WHEN** o.Item(1) = 42 executes
- **THEN** o.Item(1) returns 42 with TypeName Integer
- **WHEN** Set o.Item(2) = o2 executes
- **THEN** TypeName(o.Item(2)) is CItem and o.Item(2) Is o2 is True
- **WHEN** o is declared As Object and o.Item(3) = "late" executes
- **THEN** o.Item(3) returns "late"

### Requirement: Property stores with Optional and ParamArray indexes
The interpreter SHALL bind the value given to a Property Let or Set to its last parameter, in a class, a form and a standard
module, whether or not a Property Get shares the name. Each accessor SHALL use its own index declaration. An omitted Optional
index SHALL take its declared default, or be Missing for a Variant index without a default. A ParamArray before the value SHALL
take every index left. Too few or too many indexes SHALL raise VB6's compile error early-bound, and 449 and 450 late-bound. A
ParamArray after the value is a "Syntax error". Measured on VB6 SP6, native and p-code, in #7580
(`docs/vb6-fidelity-oracle/property-setters-with-a-left-out-index-or-a-paramarray.md`).

#### Scenario: Several indexes, some left out
- **GIVEN** a class, a form or a module declares Property Let J(Optional ByVal k As Long = 7, Optional ByVal m As String = "m", ByVal v)
- **WHEN** J = 5, J(2) = 5 and J(, "n") = 5 execute
- **THEN** Let receives 7 and "m", 2 and "m", and 7 and "n", and v = 5 each time

#### Scenario: A ParamArray before the value
- **GIVEN** the class declares Property Let PL(ParamArray a(), ByVal v)
- **WHEN** o.PL(1, 2) = 5 executes
- **THEN** a has the bounds 0 and 1, and v = 5
- **WHEN** o.PL = 5 executes
- **THEN** a has the bounds 0 and -1, and v = 5

#### Scenario: Storing with an omitted or supplied index
- **GIVEN** a class declares Property Let Item(Optional ByVal i As Long = 7, ByVal v As Long)
- **WHEN** a caller executes o.Item = 5 through a class-typed or Object variable, or calls CallByName with VbLet and value 5
- **THEN** Let receives i = 7 and v = 5
- **WHEN** a caller executes o.Item(2) = 5 through either variable
- **THEN** Let receives i = 2 and v = 5

Measured on VB6 SP6 in native code and p-code. [#6616](https://github.com/hexide-io/HexIDE/issues/6616)

#### Scenario: Class property accessors use their own defaults
- **GIVEN** the class declares Property Get Item(Optional ByVal i As Long = 3) and Property Let Item(Optional ByVal i As Long = 7, ByVal v As Long)
- **WHEN** a caller executes o.Item = 5 through a class-typed variable
- **THEN** Let receives i = 7 and v = 5
- **WHEN** the caller executes k = o.Item through that variable
- **THEN** Get receives i = 3

Measured on VB6 SP6 with `/make` in oracle PR #6645. [#6633](https://github.com/hexide-io/HexIDE/issues/6633)

### Requirement: A Private property accessor is not there for other code
The interpreter SHALL raise "Method or data member not found" for a store through a module's name or a variable of the class's own
type where the property's Let or Set is Private, `Me` included. Late-bound, a Let SHALL run the Public Get and raise 451, and a Set
SHALL raise 450. In another module, the property's bare name SHALL be an ordinary variable name. Inside its own module or class, the
bare name SHALL reach the Private accessor. Measured on VB6 SP6, native and p-code, in #7580.

#### Scenario: A Public Get with a Private Let
- **GIVEN** a class declares Public Property Get GP and Private Property Let GP
- **WHEN** o.GP = 5 executes with o declared as the class
- **THEN** "Method or data member not found" is raised, and neither accessor runs
- **WHEN** it executes with o declared As Object
- **THEN** the Get runs, and 451 is raised

### Requirement: A failed read of an object's value empties the Variant it was for
Where `r = x` raises because x gives an object without a value, or Nothing, the interpreter SHALL leave `r`, a Variant, Empty if x is a
call, an object's member, a Collection's item or a library object, and unchanged if x is a variable, a record's field, an array's element
or in parentheses. A Variant parameter, a Variant Function's own name, a record's Variant field and an element of a Variant array SHALL be
emptied alike. Whatever else a parameter shares, a typed variable or an array, SHALL keep its value, and so SHALL a ParamArray's element. Measured on VB6 SP6, native and p-code, in #8992
(`docs/vb6-fidelity-oracle/a-variant-after-a-failed-read.md`).

#### Scenario: An object's member and a variable
- **GIVEN** r holds "none", and q and k.Child hold objects of a class without a default member
- **WHEN** r = k.Child executes under On Error Resume Next
- **THEN** Err.Number is 438 and r is Empty
- **WHEN** r is "none" again and r = q executes
- **THEN** Err.Number is 438 and r is still "none"

### Requirement: Err help properties

Err SHALL expose writable HelpFile and HelpContext and read-only LastDllError. Fresh Err and Clear
SHALL provide an empty HelpFile and a zero Long HelpContext. Raise SHALL accept HelpFile and
HelpContext as its fourth and fifth arguments, preserving them through trapping. An omitted
HelpContext SHALL use 1000000 plus a built-in error number, or 1000095 for an application-defined
error. LastDllError SHALL be a zero Long while Declare calls cannot execute. Non-string HelpFile
and unmeasured HelpContext conversions SHALL be refused as not implemented.

#### Scenario: Explicit and omitted help arguments

- **WHEN** Err.Raise 5, , , "h.hlp" executes under On Error Resume Next
- **THEN** HelpFile is h.hlp and HelpContext is 1000005
- **WHEN** Err.Clear executes and then Err.Raise 5, , , , 9 executes
- **THEN** HelpFile is empty and HelpContext is 9

#### Scenario: Writable help fields and a read-only native error

- **WHEN** HelpFile is assigned "mine.chm" and HelpContext is assigned "13"
- **THEN** they read back as mine.chm and Long 13
- **AND** LastDllError reads as Long 0
- **WHEN** LastDllError is assigned 3
- **THEN** execution refuses with Can't assign to read-only property

### Requirement: Measured payment, future value and present value calculations

The interpreter SHALL execute the measured positional `Pmt`, `FV` and `PV` calls from
[#2523](https://github.com/hexide-io/HexIDE/issues/2523), preserving their exact Double bits and
measured errors. It SHALL round the base `1 + rate` to Double before retaining higher-precision
intermediates. Named calls SHALL use the measured names, including Due (#4145).
The argument and p-code domain rows measured in #4883 SHALL execute with their recorded bits and errors.
The measured long schedules SHALL return their recorded bits or error number.
Non-finite inputs SHALL refuse as unimplemented. [#4883](https://github.com/hexide-io/HexIDE/issues/4883)

#### Scenario: Ordinary loan payment retains intermediate precision
- **WHEN** a program evaluates `Pmt(0.08 / 12, 120, 10000)`
- **THEN** the result is a Double with bits `C05E54F74E50A768`

#### Scenario: The zero-rate and fractional-period cases execute
- **WHEN** a program evaluates a measured zero-rate or fractional-period call
- **THEN** its exact Double bits agree with the issue's measured row

#### Scenario: Measured invalid payment inputs report their errors
- **WHEN** a program calls `Pmt(0.1, 0, 1000)` or `Pmt(Null, 10, 1000)`
- **THEN** it raises error 5 or 94 respectively

### Requirement: Financial argument conversions and p-code errors

The thirteen financial intrinsics SHALL follow the Variant conversions, argument counts,
array errors and p-code arithmetic rows measured on SP6 in [#4883](https://github.com/hexide-io/HexIDE/issues/4883).
They SHALL preserve the recorded bits and errors, except in the explicitly refused model domains
and accepted #2524/#2525 precision differences below. Non-finite inputs SHALL remain refused.

#### Scenario: Variant scalar conversions
- **WHEN** a financial numeric argument is a numeric String, Date, Boolean, Empty, Currency or Decimal
- **THEN** it converts as CDbl does
- **WHEN** it is Null, a nonnumeric or empty String, an array, an Error value, Nothing or a Collection without an index
- **THEN** it raises 94, 13, 13, 13, 91 or 450 respectively

#### Scenario: Optional omission and excess arguments
- **WHEN** a missing Optional Variant is forwarded to an optional financial position
- **THEN** that position takes its default
- **WHEN** a call supplies too many arguments
- **THEN** it raises 450 at execution time

#### Scenario: Required omission differs from forwarded Missing
- **WHEN** Pmt is called with a required blank slot or too few arguments
- **THEN** execution raises 449
- **WHEN** a missing Optional Variant is forwarded as Pmt's required rate
- **THEN** execution raises 13

#### Scenario: Financial cash-flow array shape
- **WHEN** NPV, IRR or MIRR receives an undefined or multidimensional Double array
- **THEN** it raises 5
- **WHEN** NPV or IRR receives a Long array, Variant array, Variant holding a Double array or scalar
- **THEN** it raises 13
- **WHEN** NPV receives rate 0.1 and a Double array from 1 to 3 containing -100, 50, 60
- **THEN** the Double result has bits `C012081400C4F3E8`

### Requirement: Measured periods, interest, principal and rate calculations

The interpreter SHALL execute every measured positional NPer, IPmt, PPmt and Rate row in
[#2523](https://github.com/hexide-io/HexIDE/issues/2523), preserving exact Double bits and errors.
It SHALL use the fitted per-function spills in [Financial precision](../../../docs/financial-precision-2523.md)
and #4883's measured conversions and p-code errors. Named calls SHALL accept the measured names (#4145).
The measured domains and remaining refusals below SHALL apply.

#### Scenario: Measured long schedules and rate -1
- **WHEN** a call uses a measured long schedule or a measured rate -1 interest or principal case
- **THEN** it returns the recorded Double bits or error number from [#4883](https://github.com/hexide-io/HexIDE/issues/4883)

#### Scenario: Remaining interest and principal precision domains
- **WHEN** an IPmt/PPmt powered principal exceeds Double range
- **THEN** execution refuses with #4883, because the fitted model misses the measured 1E+308 rows by one ULP
- **WHEN** any of these functions receives a non-finite input
- **THEN** execution refuses with #4883

#### Scenario: Beginning-period interest and zero-rate interest
- **WHEN** the program evaluates the measured first-period beginning payment or zero-rate IPmt call
- **THEN** it returns positive zero or negative zero respectively, as recorded in the issue

#### Scenario: Rate depends on its initial guess
- **WHEN** the program evaluates the measured Rate calls with omitted Guess or Guess 0.5
- **THEN** each result preserves the distinct Double bits recorded in the issue

#### Scenario: Invalid periods are measured errors
- **WHEN** the program evaluates a measured invalid-period IPmt or PPmt call, or a measured failing Rate call
- **THEN** it raises error 5

### Requirement: Shell SHALL launch programs with the measured argument and result contract
`Shell` SHALL work as a function and a statement, launch asynchronously and return the process ID as
Double. Styles 0–9 SHALL select the Windows startup show state; Unix hosts SHALL
accept these styles without changing window state. WindowStyle SHALL convert through CInt and default
to 2 when omitted. Values outside 0–9 SHALL raise 5. These styles and defaults are measured in
[#4146](https://github.com/hexide-io/HexIDE/issues/4146); the original argument/result measurements are in
[the Shell oracle](../../../docs/vb6-fidelity-oracle/shell.md).
PathName SHALL convert scalar values through CStr; Empty paths and directories SHALL raise 5,
Null SHALL raise 94, arrays and Error values SHALL raise 13, Nothing SHALL raise 91, and a
Collection or form SHALL raise 450. Any other object SHALL refuse explicitly as not implemented,
without starting a process, until its default member is read
([#8046](https://github.com/hexide-io/HexIDE/issues/8046), and
[#790](https://github.com/hexide-io/HexIDE/issues/790) for a control). So SHALL unmeasured PathName
types, including UDTs and unsigned Automation values. The command SHALL end at the first NUL and
skip leading spaces. A leading Tab, an empty quoted program name, or a command line of 32,767
characters or more SHALL raise 5 on every platform.
Windows launch errors 2/3 SHALL raise 53 and 5/87/193/206/216/740 SHALL raise 5 regardless of file content
or association; batch files SHALL launch and return their process ID. Unix SHALL retain direct
launching: ENOENT for a missing program SHALL raise 53, and EACCES/ENOEXEC on an existing file
SHALL raise 5 regardless of content or execute permissions. Other launch failures, including an
existing Unix script with a missing interpreter, SHALL refuse explicitly, naming the native error.
These additional measurements are recorded in [#4406](https://github.com/hexide-io/HexIDE/issues/4406)
and [oracle PR #4721](https://github.com/hexide-io/HexIDE/pull/4721), extending
[the Shell oracle](../../../docs/vb6-fidelity-oracle/shell.md). The NUL, Tab, form and
additional launch measurements are in [#7829](https://github.com/hexide-io/HexIDE/issues/7829) and
[oracle PR #7811](https://github.com/hexide-io/HexIDE/pull/7811).

#### Scenario: A program launches a helper
- **WHEN** code calls `Shell` with a quoted executable path, arguments and an accepted explicit style
- **THEN** the helper starts and the function returns its positive process ID as Double

#### Scenario: The helper cannot be found
- **WHEN** code calls `Shell("nosuchprogram_x.exe")`
- **THEN** the runtime raises error 53

### Requirement: Reset and FileAttr
The interpreter SHALL close all open files and flush buffered writes on `Reset`, unless a module-local
Sub named Reset handles the call. `FileAttr` SHALL return Long mode values 1 for Input, 2 for Output,
8 for Append, 4 for Random and 32 for Binary (#2521, #4145). It SHALL accept the names FileNumber and
ReturnType, default ReturnType to 1 and convert it as CInt (half to even, Null error 94, bad text error 13).
A converted ReturnType other than 1 SHALL raise error 5, including the legacy handle request 2.

#### Scenario: Reset releases buffered files
- **WHEN** Reset runs with open files
- **THEN** their writes are flushed, FreeFile returns 1, and their former numbers raise error 52 in EOF and FileAttr
- **AND** closing those numbers again succeeds

#### Scenario: FileAttr arguments
- **WHEN** FileAttr receives a file number
- **THEN** it converts as CInt, including numeric strings, rounding 1.6 to 2 and raising 94 for Null
- **AND** attribute 0, 2 or 3 raises 5, and an unopened number with attribute 1 raises 52

### Requirement: CVErr SHALL construct an Error Variant

The runtime SHALL reproduce Error Variant construction, inspection, conversions, comparisons,
display and refusals measured in [#2520](https://github.com/hexide-io/HexIDE/issues/2520)
and [#2613](https://github.com/hexide-io/HexIDE/pull/2613), and the stores and CVDate conversion
measured for [#7827](https://github.com/hexide-io/HexIDE/pull/7811). It SHALL report VarType 10
and TypeName "Error". Missing SHALL remain a separate omitted-argument sentinel with its
existing measured behaviour. CVDate of one, and storing one in a variable of any other type, SHALL raise 13 (#8138).

#### Scenario: Explicit conversion differs from an implicit store
- **WHEN** a Variant holds CVErr(5)
- **THEN** CLng returns Long 5 and CStr returns "Error 5"
- **AND** storing it in a declared scalar variable, array element, Type field, ByVal parameter or function result raises error 13 before the store takes effect
- **AND** a Variant variable, array element or ByVal parameter keeps the Error value

#### Scenario: An Error value given to a control or a form
- **WHEN** a program assigns CVErr(5) to a property that holds a number, text, a Boolean, a colour or a choice, early or late bound, or passes it to Move
- **THEN** it raises error 13, and the property, position and size stay as they were (#7827)
- **AND** a picture property given one refuses as not implemented

#### Scenario: Move checks every argument first
- **WHEN** a control's Move is given an Error value or text that isn't a number in any place, or Null as Top, Width or Height
- **THEN** it raises error 13 and nothing moves (#7827)
- **AND** a value past a Long in twips raises 6, and a negative width or height 5, with nothing moved

#### Scenario: Missing and Error on typed stores
- **WHEN** an omitted Optional Variant or CVErr(5) is assigned to a declared String, Byte, Integer, Long, Single, Double, Currency, Date or Boolean variable, an array element, a Type field, a function result, or through a ByRef parameter of one of those types
- **THEN** the store raises error 13 and preserves the previous value ([VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/issues/8186))
- **AND** a Variant destination keeps the supplied value

#### Scenario: Constructing an Error value
- **WHEN** CVErr receives 1.5 or 2.5
- **THEN** it returns Error 2
- **AND** CVErr(65536) raises error 5

#### Scenario: The follow-up explicit conversions
- **WHEN** a Variant holds CVErr(5)
- **THEN** CBool, CByte, CSng and CCur return True, Byte 5, Single 5 and Currency 5
- **AND** CDec, CDate and CVDate raise error 13

#### Scenario: An Error selector compared with a number
- **WHEN** a Variant holding CVErr(5) reaches Case 5 under On Error Resume Next
- **THEN** the comparison raises 13 and runs that Case's body, retaining Err.Number after End Select

#### Scenario: Displaying an Error value
- **WHEN** Print # or Write # receives CVErr(5)
- **THEN** Print # writes "Error 5" and Write # writes "#ERROR 5#"
- **AND** implicit string coercion still raises 13

### Requirement: A control where a value is wanted SHALL be its default member

An intrinsic control given to a built-in function, a statement, a method, a property or a parameter that takes a value SHALL be the value of its
default member, bound early or late: the Text of a TextBox, ListBox or ComboBox, the Caption of a Label or Frame, the Value of a CheckBox, OptionButton,
CommandButton or scroll bar, a Shape's Shape, a Timer's Enabled, a Line's Visible, a DriveListBox's Drive, a DirListBox's Path, a FileListBox's FileName,
and Long 0 for a PictureBox or Image with no picture. `TypeName`, `IsObject`, `Array`, `CVar`, the choices of `IIf`, `Choose` and `Switch`, a Variant
parameter and a Collection's `Add` SHALL keep the control. A control whose default isn't implemented SHALL refuse, naming its type and #790, and SHALL
never be converted as an object of the host's.
Where a value is wanted, `Is` aside, Nothing SHALL raise 91, a form 450 and a control that has been removed 735. `Switch` SHALL convert its conditions
in turn, and none after the first that holds.
Measured in [the default member oracle](../../../docs/vb6-fidelity-oracle/a-control-where-a-value-is-wanted-is-its-default-member.md#a-control-given-to-a-function-a-statement-or-a-method-2026-12-23-8112-sp6).

#### Scenario: Testing whether a box is empty
- **WHEN** a TextBox holds no text and the program runs `If Len(Text1) = 0 Then`
- **THEN** the condition is True, and it is False once the box holds text

#### Scenario: Asking about the control itself
- **WHEN** `TypeName(Text1)`, `IsObject(Text1)` or `TypeName(Switch(True, Text1))` runs
- **THEN** each answers about the TextBox, not its text

#### Scenario: A picture box holding a picture, given to a function
- **WHEN** `Trim(Picture1)` or `VarType(Picture1)` runs under On Error Resume Next with a picture loaded
- **THEN** execution refuses, naming PictureBox and #790

### Requirement: Timer, Line and empty Image defaults in Let assignments

Let SHALL read a Timer's Enabled and a Line's Visible as Booleans, and an empty Image's Picture default as Long 0.
These reads SHALL work directly and through As Object, with late-bound results wrapped as Variants.
The rules are measured in [the intrinsic-control default oracle](../../../docs/vb6-fidelity-oracle/a-control-where-a-value-is-wanted-is-its-default-member.md#each-intrinsic-controls-default-member-2026-11-21-790-sp6).

#### Scenario: Writing a Timer or Line default
- **WHEN** Let assigns False to a Timer or to a Line through As Object
- **THEN** the Timer's Enabled or the Line's Visible becomes False
- **AND** the Timer's Interval or the Line's BorderStyle keeps its previous value

#### Scenario: Unsupported Line and Image defaults
- **WHEN** Let writes directly to a Line, writes to an Image, or reads the default of an Image holding a picture
- **THEN** execution refuses with NotImplementedException naming #790

### Requirement: A running Shape exposes its appearance properties

Direct and Object-bound Shape access SHALL read and write BackColor, BorderColor and FillColor as Long
OLE colours, and BackStyle, BorderStyle, BorderWidth, FillStyle and DrawMode as Integers. A saved Shape
with these members omitted SHALL read `&H80000005`, `&H80000008`, 0, 0, 1, 1, 1 and 13 respectively.
The colour range follows the shared OLE colour check. The Integer ranges are 0–1, 0–6, 1–8192, 0–7
and 1–16 respectively. A Shape SHALL read a saved DrawMode by number, store assignments for readback and
paint using Copy Pen (13). The saved spelling follows the [DrawMode measurement](../../../docs/vb6-fidelity-oracle/the-line-control.md).
The measurements are in [#8351](https://github.com/hexide-io/HexIDE/issues/8351) and the
[Shape defaults oracle](../../../docs/vb6-fidelity-oracle/a-rounded-shapes-corners.md#a-shapes-and-a-lines-defaults-2026-12-22-8006-make-native-and-p-code-sp6).

#### Scenario: Assigning a fractional or invalid value
- **WHEN** code assigns a value to a Shape appearance property
- **THEN** conversion to its declared type, including rounding ties to even, SHALL precede the range check
- **AND** a converted value outside the accepted range SHALL raise 380
- **AND** a refused value SHALL leave the old value in place

#### Scenario: Assigning Null to FillStyle
- **WHEN** code assigns Null to a Shape's FillStyle directly or through an Object variable
- **THEN** the direct store SHALL raise 94 and the Object-bound store SHALL raise 13

#### Scenario: Recolouring a Shape from code
- **WHEN** code sets FillStyle to Solid and assigns FillColor
- **THEN** the running Shape SHALL redraw its interior using the assigned colour
- **AND** changing its fill SHALL leave its other appearance properties alone

#### Scenario: Reading and writing appearance properties by name
- **WHEN** code uses VbGet, call type 3 or VbLet with `CallByName` on one of the eight appearance properties
- **THEN** the call SHALL use the same typed value as direct access
- **AND** an extra argument SHALL raise 385 and a VbLet without a value SHALL raise 446, as measured in the [intrinsic CallByName oracle](../../../docs/vb6-fidelity-oracle/every-name-on-every-intrinsic-control-through-callbyname.md)

### Requirement: Intrinsic control defaults in output and concatenation

`Print #`, `Debug.Print`, paused Immediate `?` and `&` SHALL read intrinsic control defaults supported in these contexts.
`Write #` SHALL write a Boolean control default as a Boolean and other modeled control defaults as quoted Strings,
using Let-to-String coercion. An intrinsic control with an unimplemented default in these contexts SHALL refuse
with #790, such as an Image or a PictureBox holding a picture.
The output rules are measured in [#5385](https://github.com/hexide-io/HexIDE/issues/5385).

#### Scenario: Writing a numeric default and an explicit property
- **WHEN** `Write #` receives a CheckBox control reference
- **THEN** it writes the CheckBox value as a quoted String
- **AND** `Write #` of the explicit Value property writes a bare number

### Requirement: Intrinsic control defaults as operands

`+ - * / \ Mod ^ = <> < > <= >= And Or Xor Eqv Imp Like Not` and unary `-`
SHALL read modeled intrinsic control defaults, typed early-bound and Variant late-bound.
Defaults unmodeled for operands SHALL refuse with #790, such as those of an Image or a PictureBox holding a picture. `Is` SHALL compare references.
Integer/Boolean `Mod` SHALL follow p-code. These rules are measured in
[#5504](https://github.com/hexide-io/HexIDE/issues/5504).

#### Scenario: Numeric and String defaults participate in addition
- **WHEN** a CheckBox at 1 is added to 2, or a TextBox containing "12" is added to "1"
- **THEN** the results are Integer 3 and String "121", respectively, with no error

#### Scenario: A nonnumeric TextBox compared through an Object
- **WHEN** a TextBox containing "T1" is compared with 2
- **THEN** an early-bound read raises 13
- **AND** the same comparison through an Object reference returns Boolean False with no error

#### Scenario: A PictureBox with no picture supplies Long zero
- **WHEN** Let, an operator, or output reads an empty PictureBox's default
- **THEN** the default SHALL supply Long 0, wrapped as a Variant for a late-bound reference ([#5549 measurements](https://github.com/hexide-io/HexIDE/issues/5549))
- **AND** `Picture1 + 2` yields Long 2, `2 / Picture1` raises 11, and `Write #` of the control writes `"0"`

#### Scenario: A PictureBox holding a picture refuses the unmodeled handle
- **WHEN** a PictureBox holding a picture is added to 2 under On Error Resume Next
- **THEN** execution refuses with NotImplementedException naming #790

### Requirement: A running form reads its saved Tag

A form, MDI child or MDIForm SHALL expose its own saved `Tag` as a String during its load event and
after `Load`. An ordinary form with no saved `Tag` SHALL read an empty String. See “A form's own saved
`Tag`” in [oracle PR #7561](https://github.com/hexide-io/HexIDE/pull/7561).

#### Scenario: Reading a Tag from the form file

- **WHEN** a form saved with `Tag = "saved"` runs `Form_Load`
- **THEN** `Me.Tag` reads as the String `saved`
- **AND** the caller reads the same String from the form after `Load` returns

### Requirement: New on a form creates a separate instance

Explicit `New Form2` SHALL create an instance distinct from the form's default instance, from any executing
module. Its declarations and Initialize SHALL run inside that statement. Its own Public members and calls
through an implemented interface SHALL leave it unloaded; controls and built-in members SHALL load it.
A loaded instance SHALL be retained by Forms until Unload, and an unloaded instance SHALL terminate at
its last reference's release, including statement temporaries. Forms SHALL receive the same interface
conformance check as classes when constructed. Without a forms program, construction SHALL refuse with
NotImplementedException naming #4598. These are #4598's measured VB6 SP6 rows, native and p-code agreeing.

#### Scenario: A temporary instance does not become the default

- **WHEN** a statement reads `TypeName(New Form2)`
- **THEN** Initialize runs, TypeName is "Form2", and Terminate runs at statement end without loading it
- **AND** a later read of the name Form2 creates its own default instance

#### Scenario: Unload preserves a referenced instance

- **WHEN** an instance created by New is loaded, unloaded and then used through a built-in member
- **THEN** Load runs again without Initialize, and the instance rejoins Forms

### Requirement: A With on a Variant follows the Variant

A leading-dot member in a With on a Variant SHALL belong to what the Variant holds as the statement runs: a variable, a parameter, a
ParamArray's element, an element of an array of Variants, a Type's field or a module's variable. A With on anything else SHALL stay on
the object it began with (#9065, [measured](../../../docs/vb6-fidelity-oracle/what-a-with-holds.md#a-with-on-a-variant-2026-12-26-9065-make-native-and-p-code-sp6)).

#### Scenario: The Variant is set to another object

- **WHEN** a statement in `With v` runs `Set v = other`, with v a Variant, and the next reads or writes `.X`
- **THEN** it's the other object's X
- **AND** with v an object variable it's the first one's

#### Scenario: The Variant holds no object any more

- **WHEN** it runs `v = Empty` or `Set v = Nothing`, and the next statement reads `.X`
- **THEN** that raises 424 or 91

### Requirement: With New holds an ordinary form through the block

`With New Form1` SHALL create a separate instance through the `New` expression path. The With statement
SHALL release its reference when the block ends and use the same error unwinding as `With New` of a class.
MDI forms and MDI children SHALL refuse with #7121 pending measurement. The ordinary form's lifetime was
measured in VB6 SP6, native and p-code ([oracle PR #7716](https://github.com/hexide-io/HexIDE/pull/7716)).

#### Scenario: The body uses only a Public field

- **WHEN** the body assigns only a Public field of the form
- **THEN** Initialize runs at entry, Forms.Count stays unchanged, and Terminate runs at End With

#### Scenario: The body loads or shows the form

- **WHEN** the body sets the form's Tag or calls Show
- **THEN** Load runs, and Forms holds the form after End With
- **AND** the form remains hidden after the Tag write or visible after Show

### Requirement: As New on a form creates a separate instance on first use

A local or standard-module variable declared `As New Form2` SHALL create nothing at declaration and
SHALL make its instance on first use, including `Is Nothing`, `TypeName` and a Public member. The instance
SHALL follow explicit New's loading and Unload rules. Set to Nothing SHALL release an unloaded instance;
the next use SHALL make another. An unloaded local SHALL terminate on procedure return.
Measured VB6 SP6, native and p-code: [#4640](https://github.com/hexide-io/HexIDE/issues/4640).

#### Scenario: Reusing and releasing an auto-instantiated form

- **WHEN** a local As New form is loaded through Caption, unloaded, and used through Caption again
- **THEN** Load runs again without Initialize, on the same instance
- **WHEN** it is unloaded and set to Nothing, then read with Is Nothing
- **THEN** the old instance terminates at Set and a new instance initializes, with Is Nothing reading False

#### Scenario: A module variable is distinct from the default instance

- **WHEN** a Public As New form variable is first used through its Id member, then shown and compared to Form2
- **THEN** its own Initialize precedes Show's Load and Form2 initializes a separate default instance
- **AND** the comparison reads False

### Requirement: Load accepts an element of a module-level As New form array

For a module-level array declared `As New` with a form type, `Load array(index)` SHALL load the selected
form instance using the form lifecycle measured for #822. The caption round trip was measured in
[#6403](https://github.com/hexide-io/HexIDE/issues/6403).

#### Scenario: Loading an auto-instantiated array element

- **GIVEN** a standard module declares `Public Others(3) As New Form2`
- **WHEN** Form1 runs `Load Others(1)`
- **THEN** the selected element's `Form_Load` runs once before the statement returns
- **AND** assigning "second" to `Others(1).Caption` and reading it back gives "second"

### Requirement: An object's events SHALL reach every WithEvents variable that holds it
A `WithEvents` variable SHALL hear the object it holds, whether its own class or form set it or something outside did: through a typed
reference, late-bound, or with `CallByName`. What isn't of the declared class, form or control SHALL raise 13 and leave the variable and its
connection as they were. A procedure given the variable ByRef SHALL get a copy. Listeners SHALL run in the order they connected. The list SHALL be read as the event goes round: one that connects
during the event SHALL hear it, and one that has let go SHALL NOT. A listener SHALL hear what it raises from its own `Class_Terminate` or
`Form_Terminate`. A ByRef argument of `RaiseEvent` SHALL be one variable of the event's type that all the listeners share, whatever was
written there, and an object passed ByRef SHALL last until the handler it was passed to returns.

Measured on vb6.exe, native and p-code (`docs/vb6-fidelity-oracle/custom-events--event--raiseevent--withevents.md`, #8018).

#### Scenario: Connected from outside the class
- **WHEN** a class declares `Public WithEvents A As Source` and a form runs `Set L.A = s`
- **THEN** `s`'s events SHALL run the class's `A_` handlers until `L.A` is set to something else

#### Scenario: Cancel written as a literal
- **WHEN** `RaiseEvent Tick(False)` reaches two listeners and the first sets `Cancel` to True
- **THEN** the second SHALL find `Cancel` True

#### Scenario: Connecting during the event
- **WHEN** the first listener's handler connects a third
- **THEN** the third SHALL hear that event, after the second

### Requirement: A form's events SHALL reach what listens to it
A `WithEvents` variable declared `As Form` or `As MDIForm`, in a class or a form, SHALL hear the events of the form it holds: the form's own handler
runs first, then each listener's, the one set last first, with the same ByRef arguments. The listeners SHALL be listed as the event starts, and
one that has let go before its turn SHALL be skipped, even if it has started listening again. A variable declared as the form's own class SHALL
hear only the events that form declares.

Measured on vb6.exe, native and p-code (`docs/vb6-fidelity-oracle/custom-events--event--raiseevent--withevents.md`, #8368).

#### Scenario: A resizer written as a class
- **WHEN** a class holds a form in `Private WithEvents frm As Form`, set in that form's `Form_Load`, and the form's width changes
- **THEN** `Form_Resize` SHALL run, and then the class's `frm_Resize`
- **AND** the class SHALL NOT hear the `Load` it was set in

#### Scenario: A listener cancels an unload
- **WHEN** the form's own `Form_QueryUnload` leaves `Cancel` at 0 and a listener's sets it
- **THEN** the form SHALL stay loaded and `Unload` SHALL NOT be raised

#### Scenario: Let go inside the event
- **WHEN** the form's `Form_Resize` makes a listener's variable `Nothing`
- **THEN** that listener SHALL NOT hear that `Resize` or any later one

### Requirement: Forms SHALL hold the program's loaded forms as VB6's does
`Forms` SHALL be a program global, reached where nothing the program declares claims the name. It SHALL hold the loaded
forms in the order they loaded, a form from the start of its own Load to the end of its own Unload. Its index SHALL be a
position from 0, converted as CInt converts, with no keys: any other String and Null SHALL raise 13, and a position out
of range 9.

Measured on vb6.exe, native and p-code (`docs/vb6-fidelity-oracle/the-forms-collection.md`, #2496).

#### Scenario: Closing every form from the main form's Unload
- **WHEN** Form1's `Form_Unload` runs `For Each f In Forms: Unload f: Next` with Form2 and Form3 loaded
- **THEN** Form2 and Form3 SHALL each raise QueryUnload and Unload, the `Unload f` that reaches Form1 SHALL do nothing,
  and the run SHALL end once Form1's Unload has returned

#### Scenario: Unloading by index from 0
- **WHEN** a program with Form1, Form2 and Form3 loaded runs `For i = 0 To Forms.Count - 1: Unload Forms(i): Next`
- **THEN** Form1 and Form3 SHALL unload, `Forms(2)` SHALL raise 9, and Form2 SHALL stay loaded

#### Scenario: A form reloaded goes at the end
- **WHEN** Form2, Form1 and Form3 have loaded in that order, and Form2 is unloaded and loaded again
- **THEN** `Forms` SHALL hold Form1, Form3, Form2

#### Scenario: For Each walks the forms held when it began
- **WHEN** a For Each over `Forms` unloads the last form on its first pass, and loads Form4
- **THEN** it SHALL still hand out the unloaded form when it reaches it, and SHALL NOT reach Form4

### Requirement: Forms.Add loads a separate form by name
`Forms.Add` SHALL look up the form name without regard to case and run the same creation and load steps as
`New` followed by `Load`, including through an Object. Measured on VB6 SP6, native and p-code
([#9120](https://github.com/hexide-io/HexIDE/issues/9120)). What it returns SHALL be late-bound, as `Forms(0)` is.

#### Scenario: Two calls name the same form
- **WHEN** a program calls `Forms.Add("Form2")` and then `Forms.Add("FORM2")`
- **THEN** each call returns a separate instance, hidden at the end of `Forms`, leaving the default instance alone
- **AND** a subsequent `Load` of either instance does not run `Form_Load` again

#### Scenario: The argument does not name a form
- **WHEN** the argument is a missing name, an empty String, a number, Empty, a class name or a project-qualified form name
- **THEN** `Forms.Add` raises error 424
- **AND** it raises 13 for Null and for an object with no default value, and 450 for any other number of arguments than one

#### Scenario: MDI forms
- **WHEN** `Forms.Add` names an MDI form while one is loaded
- **THEN** it raises error 426
- **AND** where it names a child and no MDI form is loaded, the MDI form loads first and stands before the child in `Forms`

### Requirement: A made program SHALL ask its forms before the system ends it
When Windows shuts down or signs out, or on Quit on a Mac, a made program SHALL raise QueryUnload with UnloadMode 2 on every
loaded form in `Forms` order, before any unloads. If one refuses, the program SHALL go on. Otherwise it SHALL raise Unload on each
in that order and end. VB6 was measured at real restarts of Windows 11
([#8606](https://github.com/hexide-io/HexIDE/issues/8606)).

#### Scenario: Unsaved work when Windows restarts
- **GIVEN** a form's QueryUnload asks whether to save, and sets Cancel when the person chooses Cancel
- **WHEN** Windows restarts
- **THEN** the question SHALL be shown once, and Cancel SHALL keep the program running with its work

#### Scenario: The second of two forms refuses
- **WHEN** the system ends a program whose Form2 sets Cancel in QueryUnload
- **THEN** Form1 and Form2 SHALL each raise QueryUnload with UnloadMode 2, neither SHALL unload, and the program SHALL go on

#### Scenario: Settings saved in Unload
- **WHEN** the system ends a program and no form refuses
- **THEN** each form's Unload SHALL run before the program ends, a Cancel set there SHALL be ignored, and no Terminate SHALL run

#### Scenario: Nothing to ask
- **WHEN** the system ends a program whose loaded forms have no QueryUnload or Unload code
- **THEN** it SHALL end at once, without holding the system up

#### Scenario: A message box is waiting
- **WHEN** the system ends a program that has such code while its `MsgBox` waits for an answer
- **THEN** no form SHALL be asked, and the program SHALL go on

#### Scenario: An error while asking
- **WHEN** a form's QueryUnload raises a run-time error it doesn't trap
- **THEN** the program SHALL show the error and end once it's dismissed

### Requirement: A form remembers its active control

A form's `ActiveControl` SHALL return its last focused control while active, inactive or hidden,
and Nothing when loaded but never shown or when no control has taken focus. Reading an unloaded
form's member SHALL load it again with no remembered control. Measured in
[#2437](https://github.com/hexide-io/HexIDE/issues/2437), oracle measurement #2279.
Reactivation raises GotFocus for the remembered control after Activate, as specified below.

Focus on a menu item SHALL preserve that value.

#### Scenario: A hidden form remembers focus
- **WHEN** a control takes focus and its form is hidden
- **THEN** the form's ActiveControl still returns that control

#### Scenario: A form loads again
- **WHEN** an unloaded form's ActiveControl is read
- **THEN** the form loads again and returns Nothing

#### Scenario: Escape closes a running form's in-window menu bar
- **WHEN** Escape closes the menu bar after its Alt access key opens a menu
- **THEN** keyboard focus SHALL return to the element that held it before the menu, or clear if none held it
- **AND** the form's `ActiveControl` SHALL report the same value as before the menu opened

Measured focus on ordinary forms in [oracle PR #7396](https://github.com/hexide-io/HexIDE/pull/7396),
cases kmt and kmn. The form's own `ActiveControl` follows by inference.

### Requirement: Access keys on a running form
Alt and a letter that a control's caption marks SHALL answer on every running form, for each letter the caption marks and
whether or not it's underlined, as measured in [#7908](https://github.com/hexide-io/HexIDE/issues/7908). A disabled or hidden control, and a
Label whose UseMnemonic is False, SHALL have none.

#### Scenario: A Label or a Frame
- **WHEN** the letter belongs to one Label or Frame
- **THEN** the focus SHALL move to the next control in tab order that the Tab key would stop at, wrapping to the first, and never into the menu
- **AND** a CommandButton or a CheckBox there SHALL be clicked, its Click before its GotFocus

#### Scenario: A letter that two controls share
- **WHEN** two or more enabled, visible controls mark the letter
- **THEN** each press SHALL go to the next of them after the focus in tab order, round and round, and click nothing
- **AND** an OptionButton SHALL be selected as it gets the focus, as the Tab key selects it. One that shares a letter wasn't
  measured in VB6

#### Scenario: The control being left has a Validate
- **WHEN** the letter would take a person from a control whose Validate sets Cancel
- **THEN** nothing SHALL be clicked, ticked or selected, and the focus SHALL stay, as measured in
  [#7947](https://github.com/hexide-io/HexIDE/issues/7947)
- **AND** when Validate allows it, it SHALL be raised once, before the Click

#### Scenario: The KeyDown of the letter
- **WHEN** a control answers to the letter
- **THEN** the control that had the focus SHALL get no KeyDown for it

### Requirement: App logging SHALL implement the measured file modes
App.StartLogging and App.LogEvent SHALL implement the file output and mode/path values measured in
[#2552](https://github.com/hexide-io/HexIDE/issues/2552). App.LogMode SHALL be a Long and App.LogPath a String;
LogPath assignment SHALL reject the write as read-only. Default and NT logging SHALL deliberately write
no operating-system event, while retaining the measured values. Unmeasured modes, conversions, encoding
and file-failure semantics SHALL fail explicitly as not implemented.

#### Scenario: File logging appends
- **WHEN** a program selects mode 2 and logs a measured event type
- **THEN** the file receives the measured padded severity, application path, integer thread id, message and CRLF
- **AND** an existing file is appended to

#### Scenario: Overwrite flag disables logging
- **WHEN** a program selects mode 18 and logs an event
- **THEN** LogMode reads Long 1 and the existing file remains unchanged

#### Scenario: Default logging selects NT without a system side effect
- **WHEN** a program logs an event without StartLogging
- **THEN** LogMode changes from Long 1 to Long 3 and LogPath remains empty
- **AND** no operating-system event is written

### Requirement: A date's mask SHALL follow the program's locale
In `Format`, a mask's `ddddd` SHALL be the short date and `dddddd` the long one, and `/` and `:` outside quotes and without a
backslash SHALL be the locale's date and time separators. `"Medium Date"` SHALL have the form VB6 has for the language. VB6 was
measured under 258 regional settings ([#8678](https://github.com/hexide-io/HexIDE/issues/8678)).

#### Scenario: A date in Germany
- **WHEN** `Format(#3/5/2026#, mask)` runs under de-DE
- **THEN** `"dd/mm/yyyy"` gives `05.03.2026`, `"ddddd"` the same and `"Medium Date"` gives `05. Mrz. 26`
- **AND** `"dd\/mm\/yyyy"` gives `05/03/2026`

#### Scenario: More than six letters
- **WHEN** a mask has seven `d`s in a row
- **THEN** they SHALL be the long date and then the day

#### Scenario: Names in a mask
- **WHEN** a mask has `dddd` or `mmmm` under ja-JP, ko-KR or a Chinese locale
- **THEN** the names SHALL be English
- **AND** under pl-PL and ru-RU a month after its day SHALL be declined, as in `5 marca`

### Requirement: FormatDateTime SHALL use the program's locale
`FormatDateTime(Expression, [NamedFormat])` SHALL return a String using `VbLocale`: omitted or 0
uses CStr's general date rendering, 1 the long date, 2 the short date, 3 the long time, and
4 24-hour hours and minutes. It SHALL accept the date serials, date text, Empty, Null and
True measured in [#2516](https://github.com/hexide-io/HexIDE/issues/2516).
NamedFormat SHALL convert as CInt does and reject formats outside 0–4 with error 5.
With typed arguments the result SHALL be a fixed String.

#### Scenario: Measured en-GB date and time
- **WHEN** `FormatDateTime(#2026-10-28 14:05:09#)` runs in the measured en-GB regional settings
- **THEN** it returns the String `28/10/2026 14:05:09`
- **AND** format 4 returns `14:05`

#### Scenario: Null date and invalid format
- **WHEN** the date argument is Null and the format is omitted
- **THEN** the result is an empty String
- **WHEN** a date is supplied with NamedFormat Null or `"x"`
- **THEN** the error is 94 or 13 respectively

#### Scenario: Select Case on FormatDateTime with a named format
- **GIVEN** `vbShortDate` and `vbLongDate` are fixed Long constants
- **WHEN** `FormatDateTime(#1/10/2000#, vbShortDate)` or `FormatDateTime(#1/10/2000#, vbLongDate)` supplies a selector in the measured en-GB regional settings
- **THEN** `Case Is < 5` converts 5 to a String and matches without an error. [SP6 measurements](../../../docs/vb6-fidelity-oracle/a-typed-selector-and-a-variant-one.md#a-built-in-constants-type-and-formatdatetime-given-one-2026-12-22-7582-sp6)

### Requirement: Money and figures SHALL follow the regional settings
`FormatCurrency` and `Format` with `"Currency"` SHALL put the currency symbol, its space, and the minus or parentheses where the
regional settings have them, with their number of decimals. `FormatNumber` and `FormatPercent` SHALL follow the settings for a
negative number. VB6 was measured under 258 languages and with each setting alone
([#8680](https://github.com/hexide-io/HexIDE/issues/8680)).

#### Scenario: An amount in Germany
- **WHEN** `FormatCurrency(-1254.25)` runs under de-DE
- **THEN** it returns `-1.254,25 €`

#### Scenario: A debt in the United States, on Windows
- **WHEN** `FormatCurrency(-1254.25)` runs under en-US
- **THEN** it returns `($1,254.25)`
- **AND** with `vbFalse` for UseParensForNegativeNumbers it returns `-$1,254.25`

#### Scenario: Groups of two sizes
- **WHEN** `FormatNumber(1254.25)` runs under en-IN, whose groups are three and then twos
- **THEN** it returns `1254.25`
- **AND** with `vbTrue` for GroupDigits it returns `1,254.25`

### Requirement: Calendar reads of a Date SHALL check its serial range

A `PropertyBag` SHALL read a Date from `Contents` with its serial intact. Converting a Date serial to
its calendar instant SHALL raise run-time error 5 for serials outside the Date range, including NaN.
The NaN error deliberately replaces the garbage date fields observed in VB6 ([oracle PR #5970](https://github.com/hexide-io/HexIDE/pull/5970)).

#### Scenario: A stored Date is one day past the range
- **WHEN** a program reads a Date with serial `2958466` from a `PropertyBag`
- **THEN** `CDbl` returns `2958466`
- **AND** `CStr` and `Year` raise error 5

### Requirement: A form without focusable controls raises its own focus events

A shown form with no focusable control SHALL raise Form_GotFocus after Form_Activate.
When another form in the program becomes active, the form losing focus SHALL raise Form_LostFocus before
Form_Deactivate (#2579; [measured activation rows](../../../docs/vb6-fidelity-oracle/a-forms-resize-activate-and-deactivate.md)).
Switching between forms by Show, SetFocus, Hide of the active form or a window-system activation SHALL
raise the old control's LostFocus, the old form's Deactivate, the new form's Activate, then the new
control's GotFocus (#3932, the same measured rows). These events SHALL wait until the running handler
returns, Form_Load included (#8066).
Unload SHALL discard the window's posted Form_LostFocus and Form_Deactivate, even if the form
loads again before the queue is drained ([#7748, measured on ordinary forms and MDI children](https://github.com/hexide-io/HexIDE/issues/7748)).

#### Scenario: Show another form and return by Hide
- **WHEN** Form1's handler shows Form2 and prints a line after Show
- **THEN** the line precedes Form1's control LostFocus, Form1 Deactivate, Form2 Activate and Form2's control GotFocus
- **WHEN** Form2 is hidden while active
- **THEN** the reverse switch raises those four events in the same order

#### Scenario: Show an empty form and switch back
- **WHEN** an empty form is shown and then another of the program's forms is activated
- **THEN** the empty form raises Activate followed by GotFocus on showing
- **AND** it raises LostFocus followed by Deactivate on the switch

#### Scenario: Unload a form before its posted focus events run
- **GIVEN** Form1 is active and neither form has focusable controls
- **WHEN** a program shows Form2, unloads Form1 and calls DoEvents
- **THEN** Form2 raises Activate and GotFocus and Form1's posted LostFocus and Deactivate are discarded
- **WHEN** the program also shows Form1 again before DoEvents and sets its caption
- **THEN** Form2 raises Activate, GotFocus, LostFocus and Deactivate, followed by Form1's Activate and GotFocus
- **AND** Form1 retains the caption set after its reload

### Requirement: A program's box SHALL give the keyboard back to the active form

A `MsgBox` or an `InputBox` SHALL belong to the window of the program's active form, whichever form, module or class shows it and however the
program was started. Once it is closed, that form SHALL still be the active one and SHALL have the keyboard. Enter SHALL answer an `InputBox`
as its OK button does, and Esc as its Cancel button does.

#### Scenario: A box over a second form
- **WHEN** Form1 has shown Form2, a control on Form2 calls a module's Sub that shows a MsgBox, and the box is closed with Enter
- **THEN** the next key goes to that control on Form2, and Form2 has raised neither Deactivate nor LostFocus

#### Scenario: A box in a program that starts with Sub Main
- **WHEN** `Sub Main` has shown a form, and the form shows an InputBox that is closed with Enter
- **THEN** the InputBox returns its text, and the next key goes to the form

#### Scenario: A box over an MDI child
- **WHEN** a control on an MDI child shows a MsgBox and the box is closed
- **THEN** the next key goes to that control

### Requirement: A modal form SHALL keep the keyboard while it's shown

A click on a form that a modal form holds SHALL neither activate it nor move the focus, and what's typed next SHALL go to the modal form's control that had the
focus ([measured](../../../docs/vb6-fidelity-oracle/several-forms-load-show-hide-modal-and-when-the-run-ends.md#a-click-on-the-form-behind-a-modal-one-and-whats-typed-next-2026-12-28-9138-make-native-sp6), #9138).

#### Scenario: The form behind is clicked
- **WHEN** Form1 has run `Form2.Show vbModal`, and somebody clicks Form1's client area or title bar, types a letter and presses Esc
- **THEN** both keys go to Form2's control, and no form raises Activate or Deactivate

### Requirement: An accepted file dialog SHALL move the current folder

When `ShowOpen` or `ShowSave` returns a file, the interpreter SHALL make the file's folder the program's current folder, and
its drive the current drive, unless `Flags` holds `cdlOFNNoChangeDir` (#7870,
[measured](../../../docs/vb6-fidelity-oracle/in-box-controls-the-commondialog.md#showopen-and-showsave) for `ShowOpen`).
`FilterIndex` SHALL come back 0 when there is no filter, and 1 when there is one.

#### Scenario: A file opened by its title
- **WHEN** a person picks a file in another folder and the program runs `Open CommonDialog1.FileTitle For Output As #1`
- **THEN** the file is written in the folder picked

#### Scenario: The folder is kept
- **WHEN** `Flags` holds `cdlOFNNoChangeDir`, or the person cancels
- **THEN** `CurDir` is what it was

### Requirement: A text box SHALL keep its caret and selection as the focus moves

A TextBox and a MaskEdBox SHALL keep their caret and selection when the focus leaves and when it comes back, by Tab as by any other way (#8025, #8027,
[measured](../../../docs/vb6-fidelity-oracle/a-text-boxs-selection-and-the-focus.md)). While the focus is elsewhere the selection SHALL be drawn only when
HideSelection is False. A ComboBox with an edit box SHALL select all its text each time the focus comes to it. That edit box SHALL take a press anywhere in the ComboBox but its border and its button, above or below the text too, and only the button SHALL open the list (#8140). A click on a Toolbar or an UpDown SHALL
leave the focus where it is. So SHALL a menu, which raises no LostFocus or GotFocus as it opens and closes (#8037); while one is open, a letter SHALL
choose its item and never a control on the form, even after the menu's own Click has moved the focus.

#### Scenario: Tab into a text box and type
- **WHEN** the caret is after the third character of `abcdefgh`, a person tabs into the box and types x
- **THEN** the box holds `abcxdefgh`

#### Scenario: A Copy button
- **WHEN** text is selected in a text box and a person clicks a CommandButton whose Click reads SelText
- **THEN** it reads the selected text

### Requirement: Leaving a control raises its Validate first

Before a press of any mouse button on an enabled control, or a Tab, arrow or access key, takes a person from one of a form's controls
to another whose CausesValidation is True, the runtime SHALL raise Validate on the last control that took the focus while its own
CausesValidation was True, whether or not it has the focus now (#7947,
[measured](../../../docs/vb6-fidelity-oracle/validate-and-leaving-a-control.md)). Going back to that control SHALL ask nothing. When
the handler sets Cancel, the target SHALL have no mouse, click or focus event, and the focus SHALL be with the control that was asked.
SetFocus, a Default or Cancel button's key, a menu's shortcut, a press on the form itself, another form and closing the form SHALL raise
none. Leaving a UserControl SHALL ask the control inside it, then the UserControl. A CommandButton has no Validate event. Each form, an
MDI form and each of its children included, SHALL have its own control to ask, and a press SHALL ask in the form it's made on.

A handler that waits, at a MsgBox or a breakpoint or behind a running handler, SHALL keep the press or key back until it answers, and
SHALL leave nothing holding the pointer. ValidateControls SHALL raise the same Validate, and error 380 when it cancels. Unload of the
form inside its Validate SHALL raise error 365.

#### Scenario: A Cancel button that skips the check
- **WHEN** Text1's Validate always sets Cancel and a CommandButton with CausesValidation False is clicked
- **THEN** the button has its Click and no Validate is raised
- **AND** a click on another TextBox next raises Text1's Validate, and the focus returns from the button to Text1

#### Scenario: A box inside Validate
- **WHEN** a button is pressed, Text1's Validate shows a MsgBox, and the mouse button is let go before the box is answered
- **THEN** the button has MouseDown and the focus once the handler allows it, and no Click
- **AND** the next click anywhere is an ordinary one

### Requirement: A UserControl raises its own mouse events

A press on a UserControl's own area SHALL raise UserControl_MouseDown, MouseUp and Click, or DblClick for the second press of a double click, in the
control's own ScaleMode, for the left, right and middle buttons. A Click SHALL need the press and the release on that area, with nothing over it by then.
The MouseMove after a release SHALL go to whatever is under the pointer once the handlers have run: any control that has a MouseMove, a UserControl or the
form. A control whose Enabled is False, or whose BackStyle is 0, SHALL leave a press on its own area to the form,
and one that is windowless with BackStyle 0 SHALL leave it a press on a Label in it too. In one that has a window, a disabled Label SHALL count as the
control's own area whatever its BackStyle. Measured: `docs/vb6-fidelity-oracle/a-usercontrols-own-mouse-events.md`
(#7936).

#### Scenario: A control that passes its click on

- **WHEN** `UserControl_Click` runs `RaiseEvent Click` and a person clicks the control
- **THEN** UserControl_MouseDown, UserControl_MouseUp, UserControl_Click, then the form's handler for its Click run, in that order

#### Scenario: A transparent control

- **WHEN** a person clicks a BackStyle 0 control where there's nothing in it
- **THEN** Form_MouseDown, Form_MouseUp and Form_Click run in the form's coordinates, and nothing runs in the control

### Requirement: A UserControl's own members answer to their bare names

In a UserControl's own code a name that is one of its own members SHALL mean that member, with or without `UserControl.` in front, unless a local
variable, a control or a procedure of the module has the name. A member HexIDE doesn't have SHALL be refused by name, never taken as a new
variable. Its own Width and Height SHALL be in twips whatever the form's ScaleMode, and whole pixels, while the form and the Extender keep the twips
they gave. Placed or moved, each of its edges SHALL go to a whole pixel, and given a Width or a Height alone, its size SHALL be rounded instead. A changed
size in pixels, by `Size` or `Move` too, SHALL raise UserControl_Resize once, before the next statement, and UserControl_Paint later if the control grew
and AutoRedraw is False. A new size of less than a pixel SHALL raise neither.
Where UserControl_Paint reaches something HexIDE can't do yet, the handler SHALL end there and the program SHALL go on. The Immediate window SHALL say so
once for each class of control and run (#9245). A run-time error in it SHALL be reported as in any other event.
Its Tag SHALL be its own, first the one in its `.ctl`, and apart from the one the form gives it, which is `Extender.Tag`. `Print` SHALL print on it, behind
`Me.` too. `UserControl.` SHALL also reach a control or a control array placed on it by its name.
Measured: `docs/vb6-fidelity-oracle/a-usercontrols-own-members.md` (#7123, #8207, #9085).

#### Scenario: A control placed on it, behind UserControl.

- **WHEN** a UserControl with a Label1 on it runs `UserControl.Label1.Caption = "a"`
- **THEN** `Label1.Caption` reads "a"

#### Scenario: A control that paints itself with an API call

- **WHEN** a form shows two controls of a project's own class, whose UserControl_Paint calls a function in user32
- **THEN** the form shows, both stay unpainted, the program goes on, and one line in the Immediate window names the class, the line and the function

#### Scenario: A colour with nothing in front

- **WHEN** a UserControl's code runs `BackColor = vbRed` and declares no BackColor
- **THEN** the control turns red, and `UserControl.BackColor` reads 255

#### Scenario: A control that keeps its height

- **WHEN** UserControl_Resize sets `Height = 600` and the form sets the control's Height to 2000
- **THEN** Resize runs twice, the second time inside the first, and the form reads 600

#### Scenario: A width that isn't whole pixels

- **WHEN** the form sets the control's Width to 1111, then to 1112
- **THEN** Resize runs once, `UserControl.Width` and `ScaleWidth` read 1110, and the form reads 1112

### Requirement: A Shape takes no mouse events

A press, a release or a move over a Shape SHALL raise the events of what is under it: the form, a Frame, a PictureBox or a Label, whichever is drawn on
top. On a UserControl with BackStyle 0 that has a window a Shape's painted part SHALL be the control's own area. Measured: `docs/vb6-fidelity-oracle/a-click-on-a-shape-or-a-line.md`
(#7979).

#### Scenario: A board drawn with Shapes

- **WHEN** a person clicks a filled Shape on a form
- **THEN** Form_MouseDown, Form_MouseUp and Form_Click run, with X and Y on the form

### Requirement: A UserControl gives the focus to its first control

A UserControl that gets the focus from Tab, Shift+Tab, SetFocus or a click on its own area SHALL give it to the first control in it that is a stop for
Tab, or leave it with the one that has it already. Tab SHALL go through the controls in it, then on to the form's next. The form's ActiveControl SHALL be the
UserControl, from the move on. A move SHALL raise EnterFocus for each UserControl entered, the innermost first, then the LostFocus and ExitFocus events going
out, then the GotFocus events going in. A windowless UserControl SHALL raise its EnterFocus after its GotFocus instead. A handler that moves the focus on SHALL
cut none of a move's events short: those of its own move SHALL follow them. Once the form has unloaded, none SHALL run but the LostFocus and ExitFocus of the
UserControl that had the focus. Going to another of the program's forms SHALL raise the events going out before Deactivate, and coming back SHALL raise
EnterFocus before that form's LostFocus and Deactivate, and the GotFocus events after Activate. From one MDI child to another, only the form's own LostFocus
SHALL come before Deactivate, and the UserControl's own events after the other child's GotFocus. Screen.ActiveControl SHALL be the control the focus is going to
before the first of these runs, and a handler that moves the focus on while a form comes back SHALL cut none of them short either. In the LostFocus and
ExitFocus of a form that is unloading, its ActiveControl SHALL be Nothing, and unloading it again SHALL do nothing. Measured: `docs/vb6-fidelity-oracle/the-focus-inside-a-usercontrol.md` (#8063).

#### Scenario: Typing after Tab

- **WHEN** a person presses Tab into a UserControl that holds a TextBox, then types k
- **THEN** the k is in the TextBox

#### Scenario: From a TextBox to a UserControl

- **WHEN** the focus moves from Text1 to UserControl1, which holds TextA
- **THEN** UserControl_EnterFocus, Text1_LostFocus, UserControl1_GotFocus and TextA_GotFocus run in that order

#### Scenario: A handler that sends the focus elsewhere

- **WHEN** UserControl1_GotFocus runs `Text2.SetFocus`, on the way from Text1 to UserControl1, which holds TextA
- **THEN** ActiveControl is Text2 at once
- **AND** TextA_GotFocus still runs, then TextA_LostFocus, UserControl_ExitFocus, UserControl1_LostFocus and Text2_GotFocus

#### Scenario: A handler that moves the focus on as its form comes back

- **WHEN** Form2 is hidden, the focus goes back to TextB in Form1's UserControl1, and UserControl_EnterFocus runs `Form1.Text2.SetFocus`
- **THEN** Form2's LostFocus and Deactivate, Form1's Activate, UserControl1_GotFocus and TextB_GotFocus still run
- **AND** then TextB_LostFocus, UserControl_ExitFocus, UserControl1_LostFocus and Text2_GotFocus

### Requirement: A move's own focus events come before those its handlers cause

The LostFocus and GotFocus of a move by Tab, an arrow, an access key or a press SHALL wait until the move has gone through, and all of them SHALL come before any that a
handler of theirs causes. So a LostFocus that gives the focus back with SetFocus SHALL keep it, however often Tab is pressed, and SHALL run once for each. A control that the
LostFocus unloads SHALL have no GotFocus. Measured: `docs/vb6-fidelity-oracle/a-lostfocus-that-moves-the-focus.md` (#9092).

#### Scenario: A check in LostFocus

- **GIVEN** `If Not IsNumeric(Text1.Text) Then Text1.SetFocus` in Text1_LostFocus, a letter in Text1 and Command1 behind it
- **WHEN** Tab is pressed
- **THEN** Text1_LostFocus, Command1_GotFocus, Command1_LostFocus and Text1_GotFocus run in that order, and ActiveControl is Text1 from the second on
- **AND** the same happens at every further Tab

#### Scenario: A button clicked beside such a check

- **WHEN** Command1 is clicked while Text1 holds a letter
- **THEN** Command1 has MouseDown and MouseUp and no Click, and Text1 has the focus

### Requirement: The focus moves on from a control that can't keep it

When code disables or hides the control with the focus, or a container of it, or unloads it, the focus SHALL go to the next control in the tab
order that can have it, and round to the first, before the statement ends. LostFocus and GotFocus SHALL come after the running handler, and an
unloaded control SHALL have no LostFocus. With no control to go to, no control is active and the form SHALL have the focus, with its GotFocus. The
next statement that lets a control have the focus, by its own or a container's Enabled or Visible, SHALL then give it to that control, whatever its
TabStop, and to the first in the tab order where a container brings several. So SHALL it on a form shown with no control that can have it. This holds on the active form, when no Validate handler has a say. With one, on a form that isn't the active one, on an MDI form or its child, and for a
UserControl, VB6 has rules of its own, which aren't built: the focus stays as it was there. Measured: `docs/vb6-fidelity-oracle/setfocus.md` (#7978).

#### Scenario: A button that disables itself

- **WHEN** Command1_Click runs `Command1.Enabled = False` and Text1 is next in the tab order
- **THEN** ActiveControl is Text1 in the next statement, and Command1_LostFocus and Text1_GotFocus run once the handler has ended

#### Scenario: Every control disabled, then enabled

- **WHEN** Text1 has the focus, and one loop disables every control and a second enables them all
- **THEN** ActiveControl is Nothing after the first loop
- **AND** it is the first control that the second loop enabled after that loop

### Requirement: A click raises MouseDown before the focus events

A click that moves the focus SHALL raise the target's MouseDown, the old control's LostFocus, the new control's GotFocus, then a button's
or a list's Click, then MouseUp (#7948, [measured](../../../docs/vb6-fidelity-oracle/validate-and-leaving-a-control.md)). ActiveControl SHALL be
the new control from MouseDown on. A CommandButton's and a CheckBox's access key SHALL give it the focus and
raise Click before the two focus events, so that a SetFocus in that Click takes the focus on, and an
OptionButton's after them. Tab SHALL pass over the form's menu bar.

#### Scenario: Clicking a button from a text box
- **WHEN** Command1 is clicked with the focus in Text1
- **THEN** Command1_MouseDown, Text1_LostFocus, Command1_GotFocus, Command1_Click and Command1_MouseUp run in that order

### Requirement: CommonDialog uses managed colour and print dialogs
The runtime SHALL route ShowColor and Action 3 to the host's managed colour chooser for measured Flags 0
and 1, and ShowPrinter and Action 5 to the host's managed print dialog for measured Flags 0 with default
page range and portrait orientation, accepting Copies 1 or 3. Unmeasured configurations and native printer
DC requests SHALL be refused as not implemented. Actual printing remains not implemented.

#### Scenario: Accepting the print dialog
- **WHEN** the user accepts the supported print configuration
- **THEN** Copies is 1, Orientation is 1 and hDC reads Long 0, with Flags unchanged
- **AND** no print job is submitted

#### Scenario: Cancelling either dialog
- **WHEN** the user cancels the colour or print dialog
- **THEN** its result properties are unchanged
- **AND** CancelError True raises 32755

### Requirement: Measured application status members

The interpreter SHALL expose App.HelpFile, App.StartMode, App.TaskVisible and IMEStatus with the
values and types measured in [issue #2551](https://github.com/hexide-io/HexIDE/issues/2551).
It SHALL refuse unmeasured IMEStatus arguments, nonempty project HelpFile values and
HelpFile/TaskVisible conversions as not implemented.

#### Scenario: Application status is read and changed
- **GIVEN** no project help file is named, App.HelpFile starts as String "" and App.TaskVisible as Boolean True
- **WHEN** a program reads App.StartMode, assigns "probe.hlp" to App.HelpFile and False to App.TaskVisible
- **THEN** the values are Integer 0, String "probe.hlp" and Boolean False respectively
- **AND** IMEStatus returns Long 0 in the no-IME host
- **AND** assigning App.StartMode raises the read-only compile diagnostic as the statement executes

### Requirement: Print writes text on a form or a PictureBox

`Print`, bare in a form or on a form or a PictureBox, SHALL draw its list at `CurrentX`, `CurrentY` in the object's font and `ForeColor`, and leave them
behind the last item, or at 0 in the object's own units on the next line. A column SHALL be the font's average character width and a zone 14 columns.
`TextWidth` and `TextHeight` SHALL give a text's size in the object's scale, as Singles.

#### Scenario: Two columns of text
- **WHEN** `Print "a", "b"` runs in MS Sans Serif 8.25, from 0, 0
- **THEN** `b` starts at 1050 twips, and `CurrentX`, `CurrentY` are 0, 195

#### Scenario: Centred text
- **WHEN** a program sets `CurrentX` to `(ScaleWidth - TextWidth(s)) / 2` and prints `s`
- **THEN** `s` stands in the middle of the form

#### Scenario: An error in the list
- **WHEN** an item of the list raises an error
- **THEN** nothing of the list is drawn, and `CurrentX` and `CurrentY` stay as they were

#### Scenario: FontTransparent is False
- **WHEN** a text is printed over a drawing with `FontTransparent` False
- **THEN** the text's cell is filled with `BackColor` first

#### Scenario: A scaled display
- **WHEN** the display's scale isn't 100%
- **THEN** letters are drawn at the screen's own scale, and `Point`, `CurrentX` and `TextWidth` answer as at 100%

#### Scenario: An MDI form
- **WHEN** a program prints on an MDI form
- **THEN** it's refused as not implemented, since what VB6 draws there isn't measured

[What VB6 does (#989)](../../../docs/vb6-fidelity-oracle/print-on-a-form-zones-columns-currentx-and-textwidth.md)

### Requirement: App flags, OLE settings and Windows identifiers

The seven OLE settings and three read-only flags on `App` SHALL use the Standard EXE values and
conversions measured in [#8842](https://github.com/hexide-io/HexIDE/issues/8842). A failed assignment
SHALL preserve the previous value. The interpreter SHALL refuse reads and writes of `App.hInstance`
and `App.ThreadID` as not implemented (#6383) only when executed, including through Object or CallByName.

#### Scenario: A program restores the default OLE message title
- **GIVEN** either OLE message title has a custom value and App.Title is "Zed"
- **WHEN** the program assigns "" or "Zed" to that message title and changes App.Title to "Two"
- **THEN** the message title reads "Two"

#### Scenario: Assigning a read-only App flag
- **WHEN** the program assigns NonModalAllowed, RetainedProject or UnattendedApp directly
- **THEN** the statement raises "Can't assign to read-only property"
- **AND** through Object or CallByName the errors are 383, 382 and 382 respectively

### Requirement: Width controls sequential Print item wrapping

The interpreter SHALL implement the `Width #` cases measured in
[#2554](https://github.com/hexide-io/HexIDE/issues/2554): CInt conversion, widths 0–255,
error 5 for 256 and -1, and error 52 for an unopened number. Zero SHALL remove the limit.

#### Scenario: Items exceed a width of five
- **WHEN** `Width #1, 5` precedes `Print #1, "ab"; "cd"; "ef"` on an Output file
- **THEN** the file SHALL contain `abcd`, CRLF, `ef`, CRLF
- **AND** an oversized item SHALL stay whole, starting a new line if the column is nonzero
- **AND** numeric padding SHALL count toward the width

#### Scenario: Position and statement boundaries
- **WHEN** a comma moves beyond the width
- **THEN** Print SHALL start a new line
- **AND** a trailing semicolon SHALL preserve the column for the next Print
- **AND** Write SHALL retain its existing unwrapped output

#### Scenario: Other measured modes
- **WHEN** Width is used on an open Binary or Input file
- **THEN** it SHALL accept the measured width of five without error
- **AND** no effect in those modes is specified by this measurement

### Requirement: Any expression supplies the file number in file statements

Wherever a file statement takes a file number, both grammars SHALL accept any expression after the `#`, a space between them
included: a variable with or without its type character, an array element, a member chain, a member of the With, a call, a bang,
a literal, or operators over them. `#i + 1` SHALL be the number `i + 1`. `Open`, `Close`, `Get`, `Put`, `Seek`, `Lock` and
`Unlock` SHALL take the expression without a `#` too.

The interpreter SHALL evaluate the expression once and make it an Integer as a store into one does: 40000 is error 6, Null 94,
a String that is no number 13, and an object with no default value the error its default read raises. A whole array or a record
SHALL be the compile error "Type mismatch", unless a Variant holds it, which is error 13.

A `#` before a value anywhere else SHALL be a "Syntax error", but for the second argument of `Input` and `InputB`, and for the
first item of a `Debug.Print` list with more after it. The interpreter SHALL refuse that last one as not implemented: VB6
compiles it, and what it prints to isn't measured.

#### Scenario: A file is read through a number in a record's array

- **WHEN** `a.b(1).c` is 7 and `Open f For Input As #a.b(1).c` opens a file
- **THEN** `Line Input #a.b(1).c, s` reads its first line, and `Close #a.b(1).c` closes it

#### Scenario: A file number is worked out

- **WHEN** `i` is 6 and a statement names `#i + 1`
- **THEN** it uses the file open as 7

#### Scenario: A number that no file can have

- **WHEN** `Print #n, "x"` runs with 40000 in `n`, a Double
- **THEN** it raises error 6

#### Scenario: A file number where a value goes

- **WHEN** a statement is `i = #i` or `s = EOF(#1)`
- **THEN** the editor marks the `#`, and the statement is refused with "Syntax error" when it runs

[What VB6 does, native code and p-code (#8787)](https://github.com/hexide-io/HexIDE/issues/8787)

### Requirement: A lock clause in Open SHALL hold against other programs
On Windows an `Open` SHALL deny other programs reading, writing or both as its lock clause says, and SHALL leave them both where it has
none or `Shared`, in all five modes. It SHALL raise 70 while another program already does what the clause denies, or doesn't share what
the file is opened for. All of it was measured ([#8723](https://github.com/hexide-io/HexIDE/issues/8723)). Elsewhere a lock is advisory:
`Lock Read Write` SHALL hold between programs that ask for one, HexIDE's own among them, and `Lock Read` and `Lock Write` hold against nobody.

#### Scenario: Two programs append to one log
- **WHEN** another program has `log.txt` open to write and shares reading and writing
- **THEN** `Open "log.txt" For Append As #1` opens it
- **AND** with both programs on one computer, whatever either prints goes to the end of the file as it is when it's written out, whole
  lines at a time, so none is lost or broken

VB6 goes on from where the file ended at the `Open`, and the last to close writes over the other's lines (measured). That isn't copied.
Two computers that append to one file on a server haven't been tried ([#8859](https://github.com/hexide-io/HexIDE/issues/8859)).

#### Scenario: A file kept for one program
- **WHEN** a program has run `Open "book.dat" For Binary Lock Read Write As #1`
- **THEN** another program's attempt to read `book.dat` fails
- **AND** a second HexIDE program's `Open` of it raises 70

#### Scenario: A program that shares only reading
- **WHEN** another program reads a file and shares only reading
- **THEN** `Open` for Binary without an `Access` clause opens it to read
- **AND** `Open` for Output or Append raises 70

### Requirement: File locks within a program

The interpreter SHALL implement Lock and Unlock for a whole file, a single record, an inclusive
`start To end` range, and `To end` with start 1, in accordance with the native and p-code measurements
in [#2553](https://github.com/hexide-io/HexIDE/issues/2553). Binary ranges SHALL count bytes and Random
ranges SHALL count records of the file's Len; sequential ranges SHALL cover the whole file. The
runtime SHALL refuse a duplicate lock or non-exact unlock with error 70, an invalid range with 63,
and an unopened number with 52. Unmeasured range conversions from types other than Byte, Integer or
Long SHALL be refused as not implemented. Locks are scoped to this program; cross-process locking is not provided.

#### Scenario: Another file number reads a locked range
- **GIVEN** two Binary handles on one file and `Lock #1, 2 To 4`
- **WHEN** `Get #2, 4, b` executes
- **THEN** it raises error 70, while `Get #1, 4, b` may read its own lock
- **AND** `Unlock #1, 2 To 3` raises 70 while `Unlock #1, 2 To 4` succeeds

#### Scenario: Closing the owner releases locks
- **GIVEN** two handles on a file and a range locked by number 1
- **WHEN** number 1 closes
- **THEN** number 2 can read the released range

### Requirement: Form termination order at the run's end

At a normal run's end, the program SHALL terminate remaining form instances in the order the project lists
its forms, and newest instance first within each form, as [#2496 measured](../../../docs/vb6-fidelity-oracle/the-forms-collection.md#the-terminates-at-the-runs-end).

#### Scenario: Creation order differs from project order

- **GIVEN** the project lists Form3, Form1, Form4, Form2
- **WHEN** instances are made in the order Form4, Form2, Form1, Form3, then a second Form2
- **THEN** termination runs Form3, Form1, Form4, the second Form2, then the first Form2

### Requirement: Mid statement spellings SHALL overwrite the existing string
`Mid` and `Mid$` statements SHALL replace at most the supplied length, replacement length and remaining
target length, without growing the target. A Variant target holding an Integer SHALL become a String. A Null target
or replacement SHALL raise 94 without changing the target. `MidB` and `MidB$` statements SHALL overwrite
bytes of the target's low-byte-first UTF-16 representation, preserving all untouched bytes and the total
character length, including when the write crosses character boundaries or has an odd byte count.
These outcomes are measured on vb6.exe SP6, native and p-code ([#2623](https://github.com/hexide-io/HexIDE/issues/2623)).

#### Scenario: A character write is clamped
- **WHEN** `s` is `"abcdef"` and `Mid$(s, 5) = "WXYZ"` runs
- **THEN** `s` is `"abcdWX"`

#### Scenario: A byte write crosses characters
- **WHEN** `s` is `"abcdef"` and `MidB(s, 2, 2) = "X"` runs
- **THEN** its character units are 22625, 0, 99, 100, 101, 102

#### Scenario: An element or a field is written where it is
- **WHEN** `Mid(a(1), 2, 2) = "XY"`, `Mid(rec.Name, 2, 2) = "XY"` or, inside `With recs(1)`, `Mid(.Name, 2, 2) = "XY"` runs, and the
  target holds `"abcdef"`
- **THEN** it holds `"aXYdef"`, and the subscripts, the start, the length and the replacement were each worked out once, in that order

#### Scenario: A target VB6 won't compile
- **WHEN** the target is a number, a Date, a Boolean, a property, an object's Public variable or a function's result
- **THEN** the statement raises VB6's compile error, "Type mismatch" for the first three and "Variable required" for the rest
  ([#8404](https://github.com/hexide-io/HexIDE/issues/8404))

#### Scenario: A Null target is preserved
- **WHEN** `v` holds Null and `Mid$(v, 1, 1) = "9"` runs
- **THEN** error 94 is raised and `v` remains Null

### Requirement: Run-time controls share one TabIndex order

A form SHALL include each control it can load or create that has a TabIndex in one order across supported
containers and control arrays. This includes Toolbar, TreeView, ListView, TabStrip, ProgressBar, StatusBar, Slider,
UpDown, FlatScrollBar, RichTextBox, MaskEdBox, MSFlexGrid, MonthView, DTPicker, Animation, SSTab and OLE
when they can load in their saved containers. A Toolbar or MonthView saved inside a Frame directly on a
form still prevents loading (#1088, #1095). ImageList and CommonDialog have no place in the order. A placed
UserControl's extender SHALL determine its own participation. ImageCombo's internal control model SHALL
accept TabIndex while the ImageCombo collection model's F5 refusal applies.

Code SHALL read the saved TabIndex and be able to move a control using its TabIndex, including through an Object
reference. Assigning a different place SHALL move intervening controls one place, and a place past the end SHALL
move the control last. Tab navigation, access keys and initial focus SHALL keep their existing eligibility rules.
A control with a TabIndex created by `Controls.Add` SHALL take the next index in the same order, including
inside a supported container. This applies to the measured `MSComctlLib.TreeCtrl.2` ProgID as well as
the intrinsic controls. `Controls.Remove` SHALL close the vacated place.
See the [VB6 SP6 measurements and saved-control evidence](https://github.com/hexide-io/HexIDE/issues/7880) and
[TabIndex and TabStop at run time](../../../docs/vb6-fidelity-oracle/tabindex-and-tabstop-at-run-time.md).

#### Scenario: A Toolbar and TreeView occupy saved places
- **GIVEN** TreeView, Text1, Toolbar, Text2, Text3(0) and Command1 have saved indices 0 through 5
- **WHEN** Text2 assigns its existing index to itself
- **THEN** all six indices retain their saved values
- **WHEN** Text2 is moved to 1
- **THEN** Text1 and Toolbar move to 2 and 3

#### Scenario: A control saved without a TabIndex line
- **WHEN** a form's file gives three controls the indices 0 to 2 and a ListView none
- **THEN** the ListView takes index 3 and the others keep theirs, also after code assigns one of them its own index

#### Scenario: A loaded control array element takes the final place
- **WHEN** code loads a new TextBox, Label, CommandButton, Frame, CheckBox, ListBox or TreeView array element on the measured form
- **THEN** it takes the next index after all controls with a TabIndex
- **WHEN** code moves another control past it and unloads the element
- **THEN** the control after it takes the vacated index

#### Scenario: An added control moves within the form's order
- **GIVEN** twelve controls occupy indexes 0 through 11
- **WHEN** code adds a TextBox through `Controls.Add`
- **THEN** it takes index 12
- **WHEN** code sets the added control's index to 0
- **THEN** the other controls move up by one
- **WHEN** code sets the added control's index to 99
- **THEN** it takes index 12 and the other controls return to their original places

### Requirement: A startup form hidden before its start ends stays hidden

A startup form SHALL NOT be shown when its Load ends if code last hid it, by `Hide` or `Visible = False`, in Load or in
Initialize. It SHALL stay loaded, the program SHALL run on, and the first `Show` SHALL raise its Resize and Activate. A form
that `Show` or `Visible = True` loads SHALL be shown whatever its Load did. A Timer SHALL tick on a loaded form whether or not
it has been shown, from its Load until it unloads. A form shown inside its own Load SHALL raise its Resize there, and its
Activate and its controls' GotFocus once Load has ended, or at a `DoEvents` in it. The measurements are #8066's.

#### Scenario: A program that starts in the background
- **GIVEN** a startup form whose Load runs `Me.Hide`
- **WHEN** the program starts
- **THEN** the form isn't on the screen, `Visible` is False, and no Resize or Activate is raised
- **AND** its Timers run, and `Form1.Show` from one raises Resize and then Activate

#### Scenario: A splash form in place of the startup form
- **WHEN** the startup form's Load runs `Form2.Show` and `Me.Hide`, in either order
- **THEN** only Form2 is on the screen

#### Scenario: Me.Show in Load
- **WHEN** a startup form's Load runs `Me.Show` and then `Text2.SetFocus`
- **THEN** `Me.ActiveControl` is Text2 at once
- **AND** Activate, Text1's GotFocus and LostFocus and Text2's GotFocus come after Load, in that order

#### Scenario: A second form that hides itself in its Load
- **WHEN** `Form2.Show` loads a form whose Load runs `Me.Hide`
- **THEN** Form2 is shown, with its Resize inside the `Show`

### Requirement: A shown form focuses its first eligible tab stop

On showing a startup form or a form through `Show vbModal` from Sub Main, the runtime SHALL focus
its first enabled, visible control in tab order with TabStop True, passing over Labels. Its GotFocus
SHALL follow Form_Activate (#2436, measured on vb6.exe, native and p-code agreeing).

#### Scenario: The first control cannot receive initial focus
- **GIVEN** Text1 precedes Text2 in tab order
- **WHEN** the form is shown with Text1 disabled, hidden or TabStop False
- **THEN** Text2 receives focus and GotFocus follows Form_Activate

#### Scenario: SetFocus before and after showing inside Load
- **WHEN** Form_Load calls Text2.SetFocus before showing the form
- **THEN** it raises error 5 and showing the form subsequently focuses its first eligible control
- **WHEN** Form_Load instead calls Me.Show then Text2.SetFocus
- **THEN** Form_Activate, the first control's GotFocus and Text2_GotFocus occur in that order once Form_Load has ended

### Requirement: Project library order determines measured bare common-control class binding
The runtime SHALL resolve the measured MSComctlLib and ComctlLib class names using the first library declaring
the name in the combined `Reference=` and `Object=` read order of the project. Form-header libraries SHALL be fallbacks after
project libraries. Qualified types SHALL select their named library. This follows the measured
[bare-name binding](../../../docs/vb6-fidelity-oracle/in-box-classes-a-bare-name-binds-to-the-first-library.md).

#### Scenario: A component precedes a reference to the other common-controls library
- **GIVEN** an MSComctlLib `Object=` line before a ComctlLib `Reference=` line
- **WHEN** code declares a bare ProgressBar variable
- **THEN** it holds Nothing until assigned and accepts an MSComctlLib ProgressBar
- **AND** assigning a ComctlLib ProgressBar raises 13 and `TypeOf` follows the same binding
- **AND** reversing the lines reverses the binding, regardless of form-header order

#### Scenario: A control object retains its declared class
- **GIVEN** MSCOMCTL.OCX referenced and a Node obtained from its TreeView
- **WHEN** code assigns it to a bare Node or qualified MSComctlLib.Node variable
- **THEN** TypeName returns INode and TypeOf matches either name
- **AND** assigning another class raises 13 without replacing the previous object

#### Scenario: Only a library declaring the name can bind it
- **GIVEN** ComctlLib before MSComctlLib in project read order
- **WHEN** code declares a bare ButtonMenu
- **THEN** it binds to MSComctlLib, since ComctlLib does not declare that class
- **AND** Tab remains qualified only, while project classes retain their existing precedence

### Requirement: CommonDialog uses the shared control library
The runtime SHALL resolve CommonDialog constants through the referenced MSComDlg library record and take its
TypeOf library identity from its component class, without a separate CommonDialog reference flag.
The designer and loader SHALL use the registered nonvisual component rather than a preserved control block.

#### Scenario: Qualified CommonDialog constants
- **GIVEN** a project referencing MSComDlg
- **WHEN** it reads `MSComDlg.cdlCancel` and `FileOpenConstants.cdlOFNReadOnly`
- **THEN** the shared library resolver returns the recorded constants (see
  [the CommonDialog oracle](../../../docs/vb6-fidelity-oracle/in-box-controls-the-commondialog.md))

### Requirement: Numeric comparison pair domains
The runtime SHALL use VB6's measured comparison domains for all six comparison operators:
Single/Double compares as Single, Single/Long as Double, Currency/Double as Currency rounded
to four decimal places, and Decimal/Double as Decimal. Narrowing SHALL NOT raise conversion
overflow during comparison. Other numeric pairs SHALL retain their existing domains.
Provenance: [numeric pair measurements](../../../docs/vb6-fidelity-oracle/numeric-type-pairs--five-arithmetic-tables-and-comparison-is-a-sixth.md#comparison-is-a-per-pair-table-and-it-narrows).

#### Scenario: Single and Double equality narrows
- **WHEN** Single 0.1 is compared with Double 0.1 in either order, typed or as Variants
- **THEN** equality is True, inequality is False, and both strict orderings are False

#### Scenario: Long retains its precision beside Single
- **WHEN** Single 16777216 is compared with Long 16777217
- **THEN** equality is False and the Single is less than the Long

### Requirement: TextBox measured keyboard codes

A runtime TextBox SHALL deliver KeyDown and KeyUp through its event queue for the
letters, top-row digits, Space, navigation/editing keys, F1–F9/F11/F12 and keypad
keys mapped by #2325's [keyboard sweep](https://github.com/hexide-io/HexIDE/issues/2325#issuecomment-6454480155),
using its measured KeyCode and held-modifier Shift mask. KeyPreview SHALL retain
the existing form-first delivery. Host-translated keypad navigation SHALL use
the navigation key received from the host. Plain Enter/Esc SHALL deliver 13/27
when no eligible Default/Cancel receiver takes them (#4371). The TextBox SHALL also report
the [measured punctuation codes](../../../docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md#the-whole-keyboard-on-a-textbox-2026-10-27)
186–192 and 219–223 with no modifier or with Shift, Ctrl or Alt. The host supplies the layout's key
and typed character. Ctrl with bracket keys 219 and 221 SHALL deliver KeyAscii 27 and 29, and
Ctrl with punctuation key 220 or 222 SHALL deliver 28.

For Ctrl+letters without a menu shortcut, KeyPress SHALL deliver the measured KeyAscii 1–26
with the same writable argument as Ctrl+A. Ctrl+C, V, X, Y, Z, H, I, J and M retain their
previous handling because the effect of swallowing those characters was unmeasured. Menu
shortcuts retain their existing KeyPress routing.

#### Scenario: Home reaches a handler before TextBox navigation
- **WHEN** Home is pressed and released in a TextBox with no modifier
- **THEN** its KeyDown and KeyUp handlers receive KeyCode 36 and Shift 0

#### Scenario: Numeric keypad Clear
- **WHEN** the host reports keypad 5 with NumLock off as Clear
- **THEN** the TextBox's KeyDown and KeyUp handlers receive KeyCode 12

#### Scenario: Ctrl+Backspace can be filtered by KeyPress
- **WHEN** Ctrl+Backspace is pressed in a TextBox
- **THEN** KeyPress receives KeyAscii 127, following KeyDown 8 with Shift 2
- **AND** the control or KeyPreview form handler can swallow it with 0 or replace it using the KeyPress character conversion
- **AND** KeyUp still receives KeyCode 8 with Shift 2
- **AND** the default editing action remains the host's behavior pending measurement

#### Scenario: Shift+Delete cuts
- **WHEN** Shift+Delete is pressed in a TextBox or a ComboBox's text with a selection
- **THEN** the selected text goes to the clipboard and out of the box, and a Locked TextBox or one with a PasswordChar does nothing
- **AND** with nothing selected it takes the letter before the caret, or the line break there, and leaves the clipboard
  ([measured](../../../docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md#shiftdelete-shiftinsert-and-the-clipboard-2026-12-26-9064-make-native-sp6-real-keys))

#### Scenario: Ctrl+Tab stays in the TextBox
- **WHEN** a focused TextBox receives Ctrl+Tab
- **THEN** KeyDown and KeyUp receive KeyCode 9 and Shift 2, with no KeyPress and no focus move
- **AND** if the [TextBox is on an SSTab page](../../../docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md#events-with-real-input), the SSTab SHALL leave its page selected and let the TextBox handle the chord

### Requirement: CommandButton Default and Cancel

CommandButton SHALL expose saved and runtime Boolean Default and Cancel properties, initially False.
Setting either to True SHALL clear that role on the other CommandButtons of the form; the last holder
in file order SHALL win on load. A button MAY hold both roles. An enabled, visible holder SHALL take
plain Enter or Esc in the tunnel phase, before any control or KeyPreview key event, including KeyUp.
Enter on a focused CommandButton SHALL click that button instead. An open ComboBox list SHALL retain
both keys, and so SHALL an open menu (#8065, [measured](../../../docs/vb6-fidelity-oracle/a-menu-and-the-default-button.md)). A hidden or disabled holder SHALL retain True without taking keys. With no receiver, a
TextBox SHALL raise KeyDown, KeyPress and KeyUp with 13 or 27, leaving single-line text unchanged;
Enter in a multi-line box SHALL insert its CRLF. These are [#4371's measured rows](https://github.com/hexide-io/HexIDE/issues/4371),
including oracle PR #4376, and the [key-event oracle](../../../docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md).
In a TextBox, Ctrl+Enter SHALL raise KeyDown/KeyUp 13 with Shift 2 and KeyPress 10. In a multi-line
box, it SHALL insert CRLF even if a Default button exists. Shift+Enter and Shift+Esc SHALL raise
KeyDown, KeyPress and KeyUp with 13 and 27 respectively, and Shift 1 on KeyDown and KeyUp.
Nested-container roles, focus-time role changes and Properties-grid exclusivity remain outside this slice.
The focused CommandButton SHALL display the default frame; otherwise only the eligible Enter receiver,
if it is a CommandButton, SHALL display it. Changing Default in code SHALL refresh the frame.
The frame SHALL occupy the outermost one DIP in the WindowFrame brush, moving the button edge inward
one DIP without changing bounds or caption position ([#4391](https://github.com/hexide-io/HexIDE/issues/4391),
including its pixel measurements from oracle PR #4577).

#### Scenario: The default frame follows focus
- **WHEN** focus moves from a TextBox to Default, Cancel, and an ordinary CommandButton
- **THEN** the frame marks the Default button initially, then only the focused button at each step

#### Scenario: A dialog takes Enter before KeyPreview
- **WHEN** a TextBox or ListBox has focus, KeyPreview is True and an eligible Default CommandButton exists
- **THEN** Enter raises only that button's Click, with no form or control key event

#### Scenario: Escape leaves an open menu
- **WHEN** a form with a Cancel button has its menu open and a person presses Escape twice, then once more
- **THEN** the menu closes with no button clicked, and the third Escape clicks Cancel

#### Scenario: Moving the role and disabling its holder
- **WHEN** a program sets Command2.Default True while Command1 holds Default
- **THEN** Command1.Default reads False and Enter clicks Command2
- **WHEN** Command2 is disabled or hidden
- **THEN** Command2.Default still reads True and Enter reaches the focused TextBox's key events

### Requirement: Measured keyboard events on buttons, lists and empty forms

CommandButton, CheckBox, OptionButton, ListBox and ComboBox Styles 0 and 2 SHALL declare
KeyDown, KeyPress and KeyUp and deliver the measured keys using the shared TextBox key-code
mapping and form-first KeyPreview path. Registration SHALL preserve their existing default
designer event. A form's zero KeyCode SHALL suppress only the
control's KeyDown. Zero KeyAscii SHALL swallow the character. Typed text SHALL use
the KeyPress character conversion. Nonzero replacements for synthesized button Space and
Ctrl+A outside a TextBox SHALL refuse until their effects are measured (#8372). The authority is #2325's
[console measurements](../../../docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md).
Enter and Esc on a form holding controls SHALL follow the CommandButton Default and Cancel requirement.

#### Scenario: A button's Space Click follows KeyUp
- **WHEN** Space is pressed and released on a CommandButton or CheckBox
- **THEN** KeyDown 32, KeyPress 32 and KeyUp 32 precede Click
- **AND** an already-selected OptionButton raises the same key events without Click

#### Scenario: A list selection is between the key events
- **WHEN** Down selects the first ListBox item or k selects the item beginning with k
- **THEN** KeyDown and any KeyPress precede Click, which sees the new ListIndex
- **AND** KeyUp follows Click

#### Scenario: A combo retains keyboard delivery with its list open
- **WHEN** Alt+Down opens a Style 0 or Style 2 ComboBox and Down advances its selection
- **THEN** DropDown follows KeyDown 40 with Shift 4 and precedes its KeyUp
- **AND** each subsequent Down raises Click between KeyDown and KeyUp only if selection moves
- **AND** focus moving among the combo and its popup items raises no extra GotFocus

#### Scenario: KeyPreview interleaves form first
- **WHEN** a key is typed into one of these controls with KeyPreview True
- **THEN** each form key event precedes its control event, before the character effect
- **AND** a form KeyAscii replacement is the value received by the control

#### Scenario: A list or a combo is one tab stop
- **WHEN** Tab or Shift+Tab is pressed in or beside a ListBox or ComboBox of any style, with items or without
- **THEN** the control is one stop, and the next press leaves it for the control before or after it
- **AND** with `TabStop` False, saved or set in code, Tab and Shift+Tab pass it, while a click and `SetFocus` still focus it
- **AND** on a form with a menu, neither key SHALL go into the menu

#### Scenario: Tab and button arrows navigate
- **WHEN** Tab moves focus or an unmodified button arrow navigates
- **THEN** neither raises key events on the button
- **AND** a ComboBox receiving focus from CheckBox Down raises only KeyUp 40

#### Scenario: An empty form receives keys directly
- **WHEN** a key is pressed on a form with no controls
- **THEN** its measured KeyDown, character KeyPress and KeyUp reach the form's handlers
- **AND** unmodified Enter and Esc use 13 and 27, and Tab raises KeyDown 9 and KeyPress 9 without KeyUp
- **AND** unmeasured modified Enter/Esc/Tab remain unmapped

#### Scenario: A form with controls receives keys directly when no control has focus
- **WHEN** `k`, Enter or F2 is pressed on an ordinary form with no focused control, including forms holding hidden or disabled controls, a Label and Line, or a disabled Timer
- **THEN** the form SHALL raise its own measured key events once with either KeyPreview setting
- **AND** `Screen.ActiveControl.Name` raises error 91
- **AND** the same key events and error 91 apply to the measured modal forms, MDI children and forms holding only a Frame, an Image, a Shape or a menu
- **AND** the MDI parent's form key handler SHALL leave a key routed to its child unhandled and raise no key event of its own
- **WHEN** a control regains focus
- **THEN** key events SHALL use the control's existing path, including form-first delivery with KeyPreview enabled

#### Scenario: Navigation keys on a form with no focused control
- **WHEN** Tab, Esc, Space or an arrow key is pressed on a form with only a hidden TextBox or disabled Timer
- **THEN** the form SHALL raise the same events as an empty form
- **AND** Tab SHALL raise KeyDown 9 and KeyPress 9 without KeyUp and leave focus where it was
- **WHEN** a control is eligible for Tab navigation but none is focused
- **THEN** Tab SHALL retain the existing focus navigation without raising the form's own key events, since what VB6
  raises there is unmeasured

[#7352 console measurements](../../../docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md#a-form-whose-controls-cant-take-the-focus-2026-12-18-7352-make-native-and-p-code-sp6).
[#7386 console measurements](../../../docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md#modal-forms-mdi-children-more-keys-and-a-forms-menu-2026-12-18-7386-and-7387-make-native-and-p-code-sp6).

### Requirement: KeyPress character conversion

A TextBox and controls using the shared KeyPress path SHALL give KeyPress the
program's single-byte ANSI code for each typed UTF-16 unit, as `Asc` reads it.
Forms without a focused control SHALL also deliver those codes. A Simple Combo
SHALL use this path for non-ASCII text and Space. A changed KeyAscii SHALL type the
low byte as `Chr` reads it. Zero and replacements outside ASCII whose low byte is
below 32 SHALL type nothing. The ASCII control-code actions SHALL retain their
existing behavior. TextBox replacements for Enter, Esc, Backspace and Ctrl+A
SHALL use the same conversion.

If the result stays unchanged, the control SHALL retain the original Unicode
text, including characters the ANSI page can only approximate. A result one handler
changed and a later one changed back SHALL count as changed. Each half of a surrogate
pair SHALL deliver a KeyPress of its own, whether the halves arrive together or, as Windows
sends them, apart, and no KeyPress SHALL run before the second half has arrived. The pair,
which VB6 can't type, SHALL be inserted intact where it fits unless either KeyPress sets 0.
A control's handlers, and the KeyPreview that sees its keys first, SHALL be those of the
module that declares it, wherever it is placed: a form's control in a UserControl hears the
form. In a UserControl, a control no module declares SHALL keep the character typed whatever
its handler sets. On a multibyte code page,
the runtime SHALL retain the existing typing path for non-ASCII input and the
refusal for non-ASCII handler results. The measurements and the Unicode
preservation decision are recorded in [#7939](https://github.com/hexide-io/HexIDE/issues/7939).

#### Scenario: KeyPreview changes an ANSI character
- **GIVEN** a TextBox on code page 1252 and KeyPreview enabled
- **WHEN** the user types é and the form changes KeyAscii from 233 to 201
- **THEN** the TextBox handler receives 201 and, if it leaves that value alone, É is typed
- **AND** if the form sets KeyAscii to zero, neither the control's KeyPress nor Change runs

#### Scenario: An ANSI best fit leaves the Unicode text intact
- **WHEN** the user types ł on code page 1252 and KeyPress leaves KeyAscii 108 unchanged
- **THEN** the control inserts ł

### Requirement: PictureBox and scroll-bar keyboard delivery

PictureBox, HScrollBar and VScrollBar SHALL declare KeyDown, KeyPress and KeyUp using the
shared control delivery path, preserving their default designer event. The measured a, Space,
Enter and Esc sequences SHALL follow [#4575](https://github.com/hexide-io/HexIDE/issues/4575)
(oracle PR #4574). Tab SHALL navigate without control key events; eligible Default/Cancel
buttons SHALL take Enter/Esc before the control. Child controls SHALL retain their own routing.

#### Scenario: Scroll-bar navigation follows writable KeyDown
- **WHEN** an unmodified arrow, PageUp, PageDown, Home or End reaches a focused scroll bar
- **THEN** KeyDown precedes any Change and KeyUp follows, without Scroll
- **AND** Left/Up and PageUp move toward Min by SmallChange and LargeChange respectively,
  while Right/Down and PageDown move toward Max, clamped to the range through VbValue
- **AND** Home goes to the lower endpoint and End to the higher, including reversed ranges
- **AND** unchanged Value raises no Change
- **AND** KeyCode 0 in the control or preview form suppresses the move, with the key handled
  before Avalonia can move it; a nonzero replacement retains the originally pressed key's move
- **AND** modified navigation retains Avalonia's existing movement

#### Scenario: A preview form suppresses only KeyDown
- **WHEN** Form KeyPreview is True and Form_KeyDown sets KeyCode to 0 on a bar
- **THEN** the control raises no KeyDown and does not move
- **AND** Form KeyUp precedes control KeyUp, and a/Space still raise form then control KeyPress

#### Scenario: PictureBox remains usable outside the tab order
- **WHEN** a PictureBox has TabStop False
- **THEN** Tab passes it by, but clicking it gives it focus and subsequent key events

### Requirement: Intrinsic scroll-bar thumb events

HScrollBar and VScrollBar SHALL offer Scroll and keep Change as the designer's default event.
The vertical bar follows the horizontal bar's measured input rule by decision in [#8082](https://github.com/hexide-io/HexIDE/issues/8082).

#### Scenario: Dragging the thumb reports each new Integer Value before a final Change
- **WHEN** the user presses and drags the thumb of an intrinsic scroll bar
- **THEN** pressing alone raises neither Scroll nor Change
- **AND** a thumb move raises Scroll after each change to the Integer Value, with no repeat for moves within the same Integer
- **AND** release raises Change once if the thumb changed the Value and the final Value differs from the starting Value
- **AND** the handlers read the current Value and receive Index when the control belongs to an array
- **AND** a program assignment to Value, an arrow or track click, or a navigation key keeps its usual Change path
- **AND** loss of capture, disabling, hiding or removal ends the drag

[VB6 SP6 horizontal scroll-bar measurements](../../../docs/vb6-fidelity-oracle/in-box-controls-the-flatscrollbar.md#events-with-real-input).

### Requirement: Runtime parsing has a sized synchronous stack

Module parsing and PrePass, SyntaxChecker and standalone expression/statement parsing SHALL run on a
dedicated 64 MiB thread, joined synchronously by the caller. Parser guards SHALL combine a count derived
from this stack and #3210's measured costs with a physical stack probe, refusing excess depth with a
catchable compile error. Execution SHALL keep its current thread and stack checks.
Parenthesis depth SHALL be checked before prediction. Conditional-expression limits remain unchanged.
For the reference nested-If shape, prediction SHALL use bounded lookahead per decision and a DFA state
count independent of nesting depth, rather than scanning to each matching End If. Adjacent module
statements SHALL remain in one module block; named module members separate those blocks.


#### Scenario: Measured VB6 nesting parses
- **WHEN** a Sub contains 7,643 nested parentheses or 7,227 nested If blocks (the #3210 reference shapes)
- **THEN** runtime parsing and declaration collection accept the module without executing its body

#### Scenario: Syntax checking runs off the caller
- **WHEN** syntax checking reports a parser error
- **THEN** the parser error callback runs on the sized worker rather than the caller or thread pool
- **AND** the error is rethrown synchronously to the caller

#### Scenario: Nested-block prediction cost
- **WHEN** cold SLL-first runtime parses contain 100 and 400 nested If blocks
- **THEN** prediction lookahead grows linearly with the input
- **AND** the DFA cache size remains bounded independently of these depths

### Requirement: VB code runs on a UI thread with a sized stack

VB code runs on the UI thread, so that thread's stack SHALL be HexIDE's choice, not the launcher's (#3228).
On Windows and Linux, the IDE and a made EXE SHALL start their UI on a new thread with a 64 MiB stack, STA on
Windows, which the process's first thread joins. The process's exit code and any exception SHALL come out as
they did from the first thread. On macOS, whose UI runs on the first thread only, the UI SHALL stay there.

#### Scenario: Deep recursion on the UI thread's stack
- **WHEN** a recursive Function calls itself 1,100 levels deep on a thread with the UI thread's stack
- **THEN** it returns its result
- **AND** a Function that recurses without bound still raises a trappable Error 28

#### Scenario: The launcher's stack limit
- **WHEN** a process on Linux starts under `ulimit -s 8192` or `ulimit -s unlimited`
- **THEN** the UI thread's stack is 64 MiB either way

### Requirement: Call depth is counted as well as probed

The stack probe sees native frames only, and a debugger's time slice releases them, so one interpreter's VB code
SHALL also raise Error 28 when it would pass 5,000 procedure activations, whatever the probe says (#3250). The count
SHALL be at least what the UI thread's stack holds of a recursive Function uninterrupted, so the probe still decides
where it can see.

#### Scenario: A runaway recursion under a time-slicing debugger
- **WHEN** a Sub calls itself without bound under a debugger that yields at every statement
- **THEN** Error 28 is raised at the 5,000th activation, and a handler can trap it

### Requirement: An unwinding error leaves each procedure with only that procedure's trace

A run-time error SHALL reach its handler in time linear in the number of procedures it passes (#3247), and so SHALL
a compile error found at run time and the signal that Stop and End unwind with (#3250). Each procedure SHALL throw
them on with only its own .NET stack trace, never the trace gathered below it, and the error SHALL otherwise be
unchanged: its number, description and Erl are what the handler reads. A frame asking whether the error halts SHALL
reuse the trap a frame above it found. Under a debugger, the unwind SHALL yield once every 32 procedures, so the
continuations of frames a time slice left waiting don't nest without bound.

#### Scenario: An error raised deep in a recursion
- **WHEN** an error is raised 400 calls deep and reaches a handler in the first procedure
- **THEN** it carries no more stack trace than the same error raised 20 calls deep
- **AND** the handler reads the same Err.Number, Err.Description and Erl as it would 3 calls deep

#### Scenario: End deep in a recursion
- **WHEN** End is reached 400 calls deep
- **THEN** its signal carries no more stack trace than End reached 20 calls deep

#### Scenario: A runaway on the UI thread's stack under a time-slicing debugger
- **WHEN** a Sub with a handler calls a Sub that recurses without bound, on a 64 MiB thread, under a debugger that
  yields every 15 ms
- **THEN** Error 28 reaches the handler in seconds, not minutes

### Requirement: Public members refused in object modules

The interpreter SHALL refuse an explicitly Public Const, fixed-length string variable or Declare
in a class or form as the program loads, with "Constants, fixed-length strings, arrays, user-defined types
and Declare statements not allowed as Public members of object modules". A Public UDT variable SHALL be refused
with the same message when instance member storage is allocated and its type is resolved at run time; a class or form never instantiated is not checked.
Measured by [#3349's oracle](../../../docs/vb6-fidelity-oracle/a-public-array-in-an-object-module.md); #3350 extends the array refusal.

A `Public Type` or a bare `Type` in a class, form or UserControl whose `VB_Exposed`
attribute is not True SHALL be refused as the program loads, with "Cannot define a Public user-defined type
within a private object module" ([#5042](https://github.com/hexide-io/HexIDE/issues/5042)).

#### Scenario: A Public UDT variable names a type collected later
- **WHEN** a class or form declares `Public t As TT` and a standard module declares `Public Type TT`
- **THEN** loading the program succeeds, and allocating the instance's member storage refuses the Public member

#### Scenario: A private object module declares a Public Type
- **WHEN** a class, form or UserControl with no `VB_Exposed = True` declares `Public Type T` or `Type T`
- **THEN** loading the program refuses it with "Cannot define a Public user-defined type within a private object module"

#### Scenario: An exposed class declares a Public Type
- **WHEN** a class whose `VB_Exposed` is True declares `Public Type T`
- **THEN** the program loads

#### Scenario: A declaration outside the measured Public object-member scope
- **WHEN** a declaration is Private, Dim, or in a standard module
- **THEN** this refusal does not apply and its existing implementation or refusal is retained

### Requirement: A tab in a ListBox item goes to the next stop

A ListBox SHALL draw what follows a tab in an item at the next stop from where the item's text starts. There SHALL be a stop
every eight average characters of the list's font, and a text that ends exactly on one SHALL go on to the next. The list of a
ComboBox SHALL draw no gap for a tab. The item's text SHALL keep its tabs in both. Stops that a program sets itself, with
`LB_SETTABSTOPS`, are not supported.

#### Scenario: Two columns
- **WHEN** the items are "Bread", a tab and "5.00", and "Tea", a tab and "1.20"
- **THEN** both prices start at the same place

[What VB6 does (#8788)](https://github.com/hexide-io/HexIDE/issues/8788)

### Requirement: A line wider than a ListBox is cut off

A ListBox without `Columns`, a DirListBox and a FileListBox SHALL show a line up to their edge, with no horizontal scroll bar, whatever
their `Style` and `MultiSelect`. `LB_SETHORIZONTALEXTENT`, by which a program asks Windows for one, is not supported.

#### Scenario: A long line
- **WHEN** an item is wider than the list
- **THEN** it's cut off at the edge, and the list shows as many lines as without it

[What VB6 does (#8827)](https://github.com/hexide-io/HexIDE/issues/8827)

### Requirement: Saved ListBox checks and columns

A ListBox SHALL read saved Style and Columns at runtime (part of #4209, measured in
[the oracle](../../../docs/vb6-fidelity-oracle/a-listboxs-page-up-checkboxes-and-columns.md)).
For Style 1 without MultiSelect, Selected(i) SHALL read check state, and Space SHALL toggle
that state with Click then ItemCheck(Item As Integer). Selected(i) = True on an unchecked item SHALL check,
select and scroll the item into view, raising ItemCheck then Click without Scroll. Unmeasured
Selected False writes on unchecked items SHALL refuse as not implemented. SelCount SHALL count checked
items. Repeated Selected(i) = True SHALL do nothing without events. Selected(i) = False on a checked
item SHALL uncheck it, leave ListIndex and Text in place, and raise ItemCheck then Click without Scroll.
ListIndex assignments SHALL raise Click when the position changes without changing checks.
AddItem and RemoveItem SHALL keep ListIndex as a position, with checks moving with their items.
Adding to an empty checkbox list SHALL set ListIndex to 0; appending to a nonempty list with ListIndex -1
SHALL retain -1. Removing the item at ListIndex SHALL move the position to the previous item, or 0
while items remain, or -1 when empty. Clear SHALL empty the list and checks and set ListIndex to -1.
The measured saved Sorted insertions SHALL keep the position and move checks with their items.
AddItem, RemoveItem and Clear SHALL raise no events. These rules are measured in
[#4209's round 2 comment](https://github.com/hexide-io/HexIDE/issues/4209), SP6 native and p-code, 2026-11-20.
A running checkbox row in a table font SHALL use the plain row height plus two pixels, with a minimum of 13 pixels.
Oracle PR #6533 measured runtime rows in six of the original table fonts for
[#6493](https://github.com/hexide-io/HexIDE/issues/6493). The Small Fonts and Times New Roman 18 entries use the
[loaded-height measurements](../../../docs/vb6-fidelity-oracle/a-checkbox-listboxs-row-height.md) for drawing rows
([#6540](https://github.com/hexide-io/HexIDE/issues/6540)).
Columns above zero SHALL arrange items down each column then across. TopIndex SHALL snap
to a column start and clamp to the last page. Measured navigation SHALL raise Click then
Scroll when the top changes; code selection SHALL scroll without Scroll.
Unmeasured mouse checkbox toggling, Style 1 with MultiSelect, runtime Style/Columns
assignments and horizontal-bar dragging retain their existing behaviour.

#### Scenario: Unchecking preserves the current position
- **WHEN** items 1 and 3 are checked, ListIndex is 3, and code sets Selected(1) = False
- **THEN** SelCount is 1, ListIndex stays 3 and Text is the text of item 3
- **AND** ItemCheck(1) precedes Click with ListIndex 3, without Scroll

#### Scenario: Inserting before a checked item
- **WHEN** a checkbox list contains i0, i1, checked i2 and checked i3, with ListIndex 2, and code adds z at 0
- **THEN** ListIndex stays 2, Text is i1, and items 3 and 4 are checked
- **AND** no event is raised

#### Scenario: Two columns of nine rows
- **WHEN** a 60-item Columns 2 list showing nine rows per column receives TopIndex = 25 then TopIndex = 59
- **THEN** the resulting top items are 18 and 45, each with one Scroll
- **AND** ListIndex = 50 from TopIndex 0 scrolls to TopIndex 36 with Click only

### Requirement: Saved Sorted list insertion

ListBoxes, including checkbox lists, and ComboBoxes saved Sorted SHALL order index-free AddItem
using the [measured binary insertion](../../../docs/vb6-fidelity-oracle/the-order-a-sorted-listbox-or-combobox-keeps.md)
(#5059). Explicit indices SHALL retain precedence over sorting; unsorted lists SHALL append.
Runtime Sorted access retains its existing behaviour. List writes and saved item loading follow the rules below (#5106, #5114).

#### Scenario: An equal item is inserted before the item probed
- **WHEN** an index-free AddItem is inserted into a sorted list
- **THEN** the search probes `(min + max - 1) / 2` and inserts before the first equal item probed
- **AND** b then B added to a sorted plain or checkbox ListBox keeps B then b

#### Scenario: A leading bracket follows ordinary text
- **WHEN** [a, z and a are added without indices to a sorted ListBox
- **THEN** its items are a, z and [a
- **AND** two leading-bracket strings compare normally

#### Scenario: Comparison follows the program locale on each host
- **WHEN** a sorted list compares two strings
- **THEN** Windows uses CompareStringEx with NORM_IGNORECASE in the program locale
- **AND** Linux/macOS use the host's case-insensitive comparison in the program culture, which can differ
  for hyphens, apostrophes and some symbols (#5105), by the Team Desk decision recorded in
  [#5059](https://github.com/hexide-io/HexIDE/issues/5059)
- **AND** ComboBox Style 1 uses the same rules as Styles 0/2, also measured in #5106

### Requirement: The last list insertion index

ListBoxes and ComboBoxes SHALL expose Integer NewIndex following the
[corrected direct-call measurements in #5106](https://github.com/hexide-io/HexIDE/issues/5106)
(SP6 native/p-code, oracle PR #5115). It SHALL start at -1, name the inserted item after AddItem
or a List append, remain unchanged on rejected mutations and text replacement, and reset to -1
on RemoveItem/Clear. Direct or typed assignment SHALL raise "Can't assign to read-only property".

#### Scenario: Explicit insertion takes precedence
- **WHEN** AddItem "c", 0 inserts into a sorted or unsorted list
- **THEN** NewIndex is 0
- **AND** removing any item resets NewIndex to -1

### Requirement: Clearing a ComboBox

`ComboBox.Clear` SHALL empty the list, clear the selection and empty `Text` without raising `Change`
or `Click`, as measured in [#7931](https://github.com/hexide-io/HexIDE/issues/7931).

#### Scenario: Clear with or without a selection
- **WHEN** code calls `Clear` on a Style 0 or 1 ComboBox with a selected item, typed text or an already empty list and text, or on a Style 2 ComboBox with a selected item
- **THEN** `Text` is empty, `ListIndex` is -1 and `ListCount` is 0
- **AND** neither `Change` nor `Click` is raised

### Requirement: Per-item Long data

ListBoxes and ComboBoxes SHALL expose indexed Long ItemData, initially 0, following #5106.
Indices SHALL convert as Integer and values as Long. Data SHALL follow items through insertion
and removal and survive text replacement, including sorted and checkbox lists. An invalid
item index SHALL raise 381. A direct or typed read without an index SHALL raise "Argument not optional".

#### Scenario: The two append forms differ
- **WHEN** a list with ItemData 10, 11 and 12 receives List(ListCount) = "w"
- **THEN** its data is 10, 11, 12, 0 and NewIndex is 3
- **WHEN** List(-1) = "w" follows
- **THEN** all five ItemData values are 0 and NewIndex is 4

### Requirement: Late-bound list member errors

A ListBox or ComboBox reached through an Object, Control or Variant variable SHALL report the
measured runtime errors in [#5117](https://github.com/hexide-io/HexIDE/issues/5117)
(SP6 native/p-code, oracle PRs #5118 and #5125). Collection items, Object/Control function results
and CallByName SHALL use the same late-bound answers measured in
[#5135](https://github.com/hexide-io/HexIDE/issues/5135) (oracle PR #5189).

#### Scenario: List and item data errors preserve the stored items
- **WHEN** code assigns a string to List(-2) or List(-3)
- **THEN** it raises error 7, "Out of memory", and ListCount retains its value
- **AND** a direct or typed write raises -2147024882 with the same description
- **WHEN** code assigns Null to ItemData(0) on a populated list
- **THEN** it raises error 13 and ItemData(0) retains its value
- **AND** a direct or typed write raises error 94

#### Scenario: Read-only or missing-index access
- **WHEN** code assigns to NewIndex or ListCount
- **THEN** it raises error 383 and NewIndex retains its value
- **WHEN** code reads List or ItemData without an index, reads ItemData(), or writes List or ItemData without an index
- **THEN** it raises error 385

### Requirement: Failed ComboBox List writes move the selection silently

The runtime SHALL apply silent selection movement before a failed ComboBox List write below -1,
following [#5134](https://github.com/hexide-io/HexIDE/issues/5134) (SP6 native/p-code, oracle PR #5159).
A late-bound reference SHALL move the selection the same way, raising 7 at the measured indexes -2 and -3
(oracle PR #5189; starting selections at -2: oracle PR #5125 and #5134's comments).
Indexes below -3 SHALL retain their existing error pending measurement.

#### Scenario: A failed ComboBox List write silently advances the selection
- **WHEN** a ComboBox with a selected item before its last receives a List write below -1
- **THEN** ListIndex advances to the next item and Text follows, without Click or Change, before the existing error
- **AND** no selection, the last item and the only item remain unchanged
- **AND** a ListBox starting at -1, 1 or 2 retains its selection, as does either control after a write past ListCount

### Requirement: Saved list records populate the running control

The runtime SHALL decode List and ItemData records using
[#5106 / #5114's measurements](https://github.com/hexide-io/HexIDE/issues/5106): counted ANSI
strings and decimal Long data. The ANSI code page for these records SHALL be the
[VB6 source code page](../serialization-round-trip/spec.md#requirement-on-windows-set-to-utf-8-sources-shall-use-the-user-locales-ansi-code-page).
At runtime, unsorted controls SHALL retain saved order and Sorted controls SHALL sort their items
stably in the program culture ([#5132 load measurements](../../../docs/vb6-fidelity-oracle/a-lists-saved-items-in-the-designer-and-at-load.md#the-order-and-itemdata-a-list-loads-with)).
The load comparison SHALL use Windows' CompareStringEx with no flags, or the program culture's
CompareInfo with CompareOptions.None off Windows. ItemData SHALL follow its item in a ListBox and
stay at its saved index in a ComboBox. Loading SHALL set NewIndex/ListIndex to -1.
Records outside load recovery SHALL remain verbatim for saving. Per
[the #5127 measurements](https://github.com/hexide-io/HexIDE/issues/5127) (oracle PRs #5130 and #5155), List
alone SHALL determine the items, with positional ItemData defaulting missing values to zero and
ignoring extras. ItemData SHALL skip spaces, tabs, CRs, LFs, vertical tabs and form feeds
(oracle PR #6134), accept one plus or minus sign that the digits follow directly, and read decimal digits
with 32-bit wrapping; anything else SHALL yield zero. Trailing record bytes SHALL be ignored.
Code page 1252 SHALL decode undefined bytes as same-number characters. Unrecovered truncated ItemData
and undecodable bytes on other code pages SHALL refuse before population with NotImplementedException
naming #5127. Unrecovered truncated List SHALL stop loading with
`Property List in <control name> could not be set`. A Style 2 ComboBox without ItemData SHALL keep
all saved items. That is a deliberate divergence: vb6.exe drops the first saved item there (measured,
oracle PR #5131), which is a defect, and the Fidelity Principle keeps HexIDE from reproducing it.
The designer SHALL draw saved ListBox and Simple ComboBox items in file order, including
Sorted lists, using the runtime font, row height and text insets, with no selection or focus rectangle
([#5121's designer measurements](https://github.com/hexide-io/HexIDE/issues/5121), oracle PR #5131).
An empty ListBox SHALL show its current Name on the first row only in the designer. Overflowing
ListBoxes with Columns 0 SHALL show a vertical scroll bar. Simple ComboBoxes SHALL show Text above the list.
Style 1 ListBoxes without MultiSelect SHALL draw unchecked boxes in the designer, using the runtime glyph.
Columns above zero SHALL flow down then across at a 120-DIP pitch in the designer, including Columns 1,
with a horizontal scroll bar on overflow. Columns 0 SHALL retain the plain layout.
Runtime Columns greater than 1 SHALL use a pitch of `(W - 3) \ Columns`, truncated, where W is Width
in twips divided by 15 and rounded half up; Columns 1 SHALL retain full-width columns
([#5133 measurements](../../../docs/vb6-fidelity-oracle/a-lists-saved-items-in-the-designer-and-at-load.md)).
By decision in #5133, pitches at other scaling factors are DIPs, Style 1 with Columns takes both layouts,
and regenerated designer previews use the same rule. IntegralHeight False and partial rows retain the
existing row count. The first checkbox item's selection colours and the glyph's unmeasured pixels remain
unchanged. Styles 0 and 2 ComboBox drawing is unchanged.

#### Scenario: Saved items appear in the designer picture
- **WHEN** the designer draws a ListBox saved with s2, s1, s3
- **THEN** all three appear from the top in saved order without selection or focus
- **AND** each row’s text has the same top, bottom and horizontal insets as a run
- **AND** row heights match a run: 13 pixels at MS Sans Serif 8 and 18 at Arial 12 at 96 dpi
- **WHEN** it draws a 645-twip ListBox saved with item1 through item12
- **THEN** item1 through item3 and a vertical scroll bar are visible
- **WHEN** it draws a 1215-twip Simple ComboBox saved with p, q, r
- **THEN** its Text appears in the edit box and all three items appear below it

#### Scenario: The empty ListBox name belongs to the designer
- **WHEN** a ListBox named List2 has no saved List line
- **THEN** the designer draws List2 on the first row
- **AND** the running control remains empty

#### Scenario: Counted records load with no initial selection
- **WHEN** an unsorted ListBox loads s2, s1, s3 with ItemData 20, 10, 30
- **THEN** those items and values remain in saved order, with NewIndex and ListIndex both -1
- **AND** an unsorted AddItem "n" gives NewIndex 3 with ItemData 0
- **AND** nonempty records use a two-byte count, ignored two-byte field and strings with two-byte lengths;
  an empty record is a zero count alone

#### Scenario: A sorted ListBox loads its data with its items
- **WHEN** a sorted ListBox of Style 0 or 1 loads b, a, c with ItemData 1, 2, 3
- **THEN** it lists a, b, c with ItemData 2, 1, 3 and NewIndex and ListIndex both -1

#### Scenario: A sorted ComboBox loads its data at its saved indexes
- **WHEN** a sorted ComboBox of Style 0, 1 or 2 loads b, a, c with ItemData 1, 2, 3
- **THEN** it lists a, b, c with ItemData 1, 2, 3 and NewIndex and ListIndex both -1

#### Scenario: An end-of-file cut in a form's saved list records
- **WHEN** a ListBox or Style 2 ComboBox in a VB.Form has a final .frx record that ends between entries,
  or a final List record that ends in an item's text
- **THEN** loading SHALL log the failing property at the control's Begin line and mark the form loaded with errors
- **AND** the complete List entries and positional ItemData, with zero for missing values, SHALL supply the run and designer
- **AND** Save As SHALL write the recovered records, with the longest retained List entry's byte length in the second field
  of each rewritten nonempty record, and omit any ItemData entries beyond the recovered list
  ([#5147](https://github.com/hexide-io/HexIDE/issues/5147), oracle PR #5314; [List field measurement](../../../docs/vb6-fidelity-oracle/vb6-on-windows-set-to-code-page-65001.md))

#### Scenario: The measured loading scope
- **WHEN** saved items are loaded
- **THEN** Properties-window list/data editing, general record writing and CallByName remain outside this change
- **AND** non-ASCII saved-text fidelity outside code page 1252 remains unmeasured

### Requirement: ListBox TopIndex assignments report a changed top row

A populated ListBox with measurable rows SHALL expose TopIndex and coerce assignments through the standard Integer store
(#3275, measuring PR #3286). An assignment SHALL clamp to the last page and raise Scroll once,
synchronously, only if the resulting top row changes. The handler SHALL read the new TopIndex.
An index below zero or at or above ListCount SHALL raise error 380 without Scroll.
TopIndex SHALL behave identically for MultiSelect 0, 1 and 2, including on a loaded hidden form
(#3986, measurements in oracle PR #4021). Hidden lists SHALL clamp using their actual row layout,
raise Scroll synchronously for each move, and retain the resulting top row when shown.
Vertical scroll-bar pointer input SHALL raise Scroll once per changed top row, including each thumb move,
but not on release without movement. Navigation by Down, Up, Page Down, Home or End SHALL raise Click
then Scroll when the top row changes, with the new TopIndex readable in both handlers. A key that
changes only selection SHALL raise Click alone. Wheel input and ListIndex assignments SHALL NOT raise Scroll.
Page Down SHALL move keyboard focus to the selected item so subsequent arrow navigation continues
from it (#3275). Native-message Scroll delivery remains pending (#3986).

A TopIndex assignment after ListIndex or Selected in the same execution SHALL remain in effect after
queued dispatcher work runs (#4229, measured in the issue). Code selection before the form is shown
SHALL bring the selected item into view when it is shown unless a later TopIndex assignment supersedes that scroll.
On a MultiSelect list, `Selected(i) = True` SHALL bring the item into view the same way, the least scroll that shows
it, and SHALL NOT raise Scroll (measured on vb6.exe, #4229).

#### Scenario: TopIndex follows code selection
- **WHEN** a 60-item list showing 11 rows executes `ListIndex = 50` then `TopIndex = 20`
- **THEN** after dispatcher processing ListIndex remains 50 and TopIndex remains 20
- **AND** only the TopIndex assignment raises Scroll

#### Scenario: Page Down followed by Up with item focus
- **WHEN** an item has keyboard focus and Page Down changes the selection, followed by Up
- **THEN** Page Down gives its selected item keyboard focus
- **AND** Up selects and focuses the preceding item, raising Click

#### Scenario: Move and repeat the top row
- **WHEN** TopIndex changes from 0 to 5 and is then assigned 5 again
- **THEN** the first assignment raises Scroll with TopIndex 5 inside the handler
- **AND** the second assignment raises no Scroll

#### Scenario: Assign beyond the last page
- **WHEN** a 60-item list showing 11 rows is assigned TopIndex 59
- **THEN** TopIndex becomes 49 and Scroll is raised only if that changes the top row
- **AND** assigning 60 or -1 raises 380 without changing the row or raising Scroll

### Requirement: Measured net present value and authorized cash-flow models

The interpreter SHALL execute all five positional NPV rows measured in
[#2525](https://github.com/hexide-io/HexIDE/issues/2525), preserving Double subtypes,
exact result bits and measured error numbers. It SHALL retain the base and sum while rounding
each cumulative discount power to Double as described in
[Cash-flow precision](../../../docs/financial-precision-2525.md).
Named NPV calls SHALL accept Rate and ValueArray (#4145).
The conversions, array shape errors and arithmetic errors measured in #4883 SHALL execute.
Non-finite arguments SHALL refuse as unimplemented. IRR and MIRR SHALL execute the closest 64-bit models
recorded in the precision note (Horner masks 9 and 84), authorized by Jen’s 2026-11-17 decision
in #2525, preserving their documented computed bits and measured error numbers. Their
measured argument conversions, sign domains, nonconvergence and ReinvestRate -1 cases in #4883
SHALL execute with the measured error numbers. Negative MIRR radicands SHALL raise error 5,
including for odd roots. A zero IRR guess SHALL remain refused pending a model that matches
the measured results. The leading-zero IRR and loss/10,001-flow MIRR rows
SHALL use those same closest models under the standing precision exception, retaining the
computed bits documented in the precision note. Their accepted #2525 results SHALL remain unchanged.

#### Scenario: Every cash flow is discounted
- **WHEN** NPV is called with rate 0.1 and the measured five-element Double array a
- **THEN** it returns a Double with bits `409C45757D31FA2E`

#### Scenario: Invalid NPV rate or unallocated array
- **WHEN** NPV is called with the measured rate -1 or unallocated Double array
- **THEN** it raises error 5

#### Scenario: Authorized approximate cash-flow results
- **WHEN** IRR(a) or MIRR(b, 0.1, 0.12) is called with the measured Double arrays
- **THEN** the Double result has bits `3FC875EFF17028E0` or `3FB94260ED23798E`, respectively
- **AND** the documented differences from VB6 remain explicit

#### Scenario: Measured cash-flow errors
- **WHEN** IRR(cs), MIRR(cs, 0.1, 0.12), or MIRR(b, -1, 0.12) is called
- **THEN** the error number is 5, 11, or 5, respectively

#### Scenario: Measured cash-flow domains and remaining precision gaps
- **WHEN** IRR has the measured nonconvergence, or MIRR has ReinvestRate -1 or a negative radicand in #4883
- **THEN** it raises error 5
- **WHEN** IRR has a zero guess
- **THEN** execution stops with HexIDE's not-implemented error naming #4883

#### Scenario: Additional authorized closest-model cash flows
- **WHEN** IRR receives {0, -100, 110}, or MIRR receives {-1000, 1, 1} or -1000 followed by 10,000 ones at rates 0.01
- **THEN** the computed Double bits are `3FB9999999999994`, `BFEE90BA55C3468C` or `3F8400F70D38208B` respectively
- **AND** the #4883 measured bits and small differences remain documented in the precision note

### Requirement: Windows program dates use Windows locale data
On Windows, for a locale whose default calendar is Gregorian, the interpreter SHALL take
short and long date patterns, date separators, month names (including genitive and abbreviated
forms), and day names (including abbreviated forms) from Windows NLS for the program locale.
It SHALL permit user overrides only when the culture's UseUserOverride is true and its name
matches the Windows user's locale, and request no user overrides otherwise (#2041).
Off Windows, when the .NET default calendar is Gregorian and the table's calendar is a defined
GregorianCalendarTypes value, the interpreter SHALL use the checked-in Windows default date data,
including era text, through the same mapping (#3928). Missing locales, non-Gregorian defaults and
time formats SHALL retain their existing behaviour. The table SHALL record its source Windows build;
Windows user customisations SHALL NOT travel to other hosts.

For an unquoted era token in these NLS patterns, the interpreter SHALL write Windows' era
text as a literal. This deliberately diverges from vb6.exe, which writes literal `gg`:
HexIDE honours the locale rather than reproducing an unexpanded token (#3946;
[measurement in #3979](https://github.com/hexide-io/HexIDE/pull/3979), oracle page
`docs/vb6-fidelity-oracle/a-long-date-pattern-with-an-era.md`).

#### Scenario: Off-Windows short date order
- **WHEN** a program in es-US formats 31 December 2000 as Short Date off Windows
- **THEN** it writes `12/31/2000` and CDate reads that text back as 31 December 2000
- **AND** the output follows the Windows 10.0.26100 measurements in [#3928](https://github.com/hexide-io/HexIDE/issues/3928)

#### Scenario: Windows long date with an era
- **WHEN** a Windows program in byn-ER formats 31 December 2000 as Long Date
- **THEN** the era is the text returned by GetDateFormatEx for `gg`, rather than .NET's era name or VB6's literal `gg`

#### Scenario: Measured en-GB long date
- **WHEN** a Windows program in en-GB formats 1 January 2000 as Long Date
- **THEN** it writes `01 January 2000`, as measured on vb6.exe native and p-code in #783

### Requirement: ProgressBar code-only Increment extension
The runtime SHALL expose `Increment` on both ProgressBar libraries with one required argument,
`MemberOrigin.HexIde` and `IsFrmProperty` false. It SHALL convert through Value's assignment path and
clamp the sum to Min/Max. The Object Browser SHALL list it with a localized HexIDE extension description.
Strict-mode filtering remains deferred.

#### Scenario: Increment clamps and accepts either library
Contract: [#1116](https://github.com/hexide-io/HexIDE/issues/1116); Value conversions:
[ProgressBar oracle](../../../docs/vb6-fidelity-oracle/in-box-controls-the-progressbar.md).

- **WHEN** either library's ProgressBar receives `Increment n`
- **THEN** Value becomes Value plus the converted Single argument, clamped to Min and Max
- **AND** a failed conversion leaves Value unchanged with the existing Value conversion error

#### Scenario: Required argument is missing
- **WHEN** code calls `ProgressBar1.Increment` without an argument
- **THEN** the runtime raises Argument not optional and leaves Value unchanged

### Requirement: Floating point converted to Decimal
The runtime SHALL convert a Double to Decimal at 15 significant digits and a Single at 7 significant
digits, rounding the exact binary value half to even, including implicit Decimal arithmetic and numeric
formatting. This rule covers values whose significant digits fit within Decimal's 28 decimal places;
the scale-28 anomalies retain the existing conversion pending a measured rule.
Provenance: [SP6 native and p-code measurements, #4017](https://github.com/hexide-io/HexIDE/pull/4017).

#### Scenario: Decimal and String rounding differ
- **WHEN** code evaluates `CDec(1234567890123445#)`
- **THEN** the Decimal value is 1234567890123440
- **AND** `CStr` keeps its distinct rounding rule

#### Scenario: A numeric string is a Date serial
- **WHEN** code evaluates `CDate("24.0")` under en-GB
- **THEN** its serial is 24, representing 23 January 1900 at midnight
- **AND** numeric strings outside the Date range raise error 13
- **AND** `IsDate("24.0")` is False, as the String-to-Date measurements in #967 record

### Requirement: Intrinsic list code-only search extensions
Under [#1116](https://github.com/hexide-io/HexIDE/issues/1116), ListBox and every ComboBox style
SHALL expose code-only `FindString(s [, startIndex])` and `FindStringExact(s [, startIndex])`.
Search SHALL ignore case, match a prefix or whole item respectively, start after startIndex
(default -1), wrap once, and return a Long index or -1. It SHALL preserve readable control
state and saved form values.

#### Scenario: Search wraps and distinguishes a prefix from a whole item
- **GIVEN** a list containing `Alpha`, `alphabet`, `Beta`
- **WHEN** code calls `FindString("ALP", 1)`
- **THEN** it returns Long 0
- **AND** `FindStringExact("ALP")` returns Long -1
- **AND** the selection and form serialization are unchanged

#### Scenario: Missing required search argument
- **WHEN** either search method is called without its required string argument
- **THEN** the runtime raises error 449

#### Scenario: Extension origin and browser description
- **GIVEN** either intrinsic control's member table
- **THEN** both search methods are marked HexIde and not persisted
- **AND** the Object Browser describes them with the shared HexIDE extension localisation key

### Requirement: StrConv gives the bytes of a text, and the text of bytes

`StrConv` with `vbFromUnicode` SHALL give a String of the text's bytes in the ANSI code page, and with `vbUnicode` the text that a String's or a
Byte array's bytes are in it. A LocaleID SHALL pick that locale's code page. The String MAY hold an odd number of bytes, and SHALL keep them in a
variable, an element, a field, a Byte array, a String or Variant parameter and a Function's result.

#### Scenario: To bytes and back
- **WHEN** a program stores `StrConv("ABC", vbFromUnicode)` into a Byte array, and then `StrConv(b, vbUnicode)` into a String
- **THEN** the array holds 65, 66 and 67, from 0 to 2, and the String is "ABC"

#### Scenario: A procedure that takes bytes
- **WHEN** a program passes `StrConv(s, vbFromUnicode)` to a parameter `b() As Byte`
- **THEN** the procedure gets the bytes of `s`

[What VB6 does (#8828)](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/text-to-bytes-and-back.md)

### Requirement: A Byte array is the String of its bytes

A one-dimensional Byte array stored into a String SHALL give the String of its bytes, and one never dimensioned the empty String. `CStr`, `Left`,
`Right`, `Mid`, the case and trim functions, `StrReverse`, `Replace`, `Split`, `LeftB`, `RightB` and `MidB` SHALL take one the same way, and so
SHALL `&` with a Variant that holds one, `Print #` and `Write #`. The other text functions SHALL raise 13, as in VB6.

#### Scenario: Bytes into a String
- **WHEN** `s = b` runs with `b` holding 65, 0, 66 and 0
- **THEN** `s` is "AB"

### Requirement: Fixed-length scalar String storage
The interpreter SHALL allocate module, local and Static scalar `String * N` variables with N NUL
characters. Each store SHALL convert to String, truncate on the right or pad on the right with spaces
to N characters. Null SHALL raise 94 and leave the stored value unchanged. N SHALL be an integer literal
or numeric Const from 1 to 65,526, rounded half to even (including numeric text and Date serials); an invalid length SHALL report "Invalid length for fixed-length
string", and a variable width SHALL report "Constant expression required".

Measured native and p-code behaviour: [#179](https://github.com/hexide-io/HexIDE/issues/179), supervisor
comment and oracle PR #4019. Array elements and Type fields SHALL retain their declared widths,
initialise to N NULs and coerce each store. Erase SHALL reset a fixed array to NULs and plain ReDim SHALL keep
its element width. Whole-record copies SHALL own independent fields, and Len SHALL count a fixed String
field by its width (Integer plus String * 4 is 6). ByRef String/Variant parameters SHALL copy the padded
value in and coerce the copy out on return. Get/Put SHALL omit length prefixes for fixed Strings and Type
fields, using their declared widths
([measured record rows](../../../docs/vb6-fidelity-oracle/random-and-binary-files-get-put-and-len.md)).
Scalar fixed-length String parameters SHALL report "Expected array"; Function and Property Get returns SHALL
report "Expected: end of statement".

#### Scenario: Padding is part of the value
- **WHEN** a `String * 5` variable receives `"ab"`
- **THEN** it holds `"ab   "`, differs from `"ab"`, and retains the spaces through concatenation and copies
- **AND** Len returns Long 5 and LenB returns Integer 10

#### Scenario: In-place scalar writes
- **WHEN** Mid, LSet or RSet writes a fixed-length scalar String
- **THEN** it retains its declared width
- **AND** both LSet and RSet retain the leftmost characters of an overlong source

### Requirement: Fixed-length String arrays and parameter storage

The interpreter SHALL implement the fixed String array storage, ReDim and parameter rows measured
native and p-code in [#179](https://github.com/hexide-io/HexIDE/issues/179) (oracle PR #4923),
raising errors as the statements and calls execute.

#### Scenario: Whole-array stores
- **WHEN** a dynamic fixed String array, including a Type field, receives a matching-width fixed String array
- **THEN** it owns an independent copy, or becomes unallocated if the source is unallocated
- **AND** static targets and declared arrays of incompatible widths or String kinds report "Can't assign to array"
- **AND** an incompatible Variant or expression source raises 13 without changing the target
- **AND** coercing a fixed String array into Variant reports "Can't assign or coerce array of fixed-length string or user-defined type to Variant"
- **AND** storing one into a variable declared with a scalar type, such as a String or a Long, reports "Type mismatch"

#### Scenario: ReDim As keeps the declared width
- **WHEN** ReDim or ReDim Preserve names the same fixed String width
- **THEN** new elements contain N NULs and surviving preserved elements retain their values
- **AND** changing width or switching between fixed and variable Strings reports "Can't change data types of array elements"
- **AND** ReDim As on a new local name declares its width even under Option Explicit

#### Scenario: Fixed String array parameters share storage
- **WHEN** a fixed String array is passed to an array parameter of the same width
- **THEN** element stores and ReDim of a dynamic array reach the caller
- **AND** a fixed String array passed to a variable String array parameter, or any other array or a Variant holding one passed to a fixed-width array parameter, reports "Type mismatch: array or user-defined type expected"
- **AND** differing fixed widths remain explicitly not implemented because native and p-code disagree

#### Scenario: A Variant parameter retains a String
- **WHEN** a fixed String is passed ByRef to a Variant parameter
- **THEN** the parameter uses ordinary String storage, converts stores to String and raises 94 on Null without changing its value
- **AND** copy-out coerces to the caller's width

#### Scenario: Other measured ByRef types refuse fixed String lvalues
- **WHEN** a fixed String scalar, array element or Type field is passed ByRef to Integer, Long, Single, Double, Currency, Byte, Boolean, Date or Object
- **THEN** the call reports "ByRef argument type mismatch"
- **AND** passing a scalar to a String or Variant array parameter reports "Type mismatch: array or user-defined type expected"

### Requirement: Fixed-length String array file records

The interpreter SHALL implement the Binary and Random fixed String array Get/Put rows measured native
and p-code in [#179](https://github.com/hexide-io/HexIDE/issues/179), recorded in the
[fixed String oracle](../../../docs/vb6-fidelity-oracle/fixed-length-strings.md#arrays-of-fixed-length-strings-the-width-and-parameters-2026-11-19-179).
Double-byte array code pages and Random Get into a fixed String array SHALL remain explicitly not
implemented pending measurements. Types containing array fields SHALL use the packed record layout measured in [#4925](https://github.com/hexide-io/HexIDE/issues/4925), including fixed String array fields without length prefixes.

#### Scenario: Put writes fixed-width elements
- **WHEN** Put writes a fixed String array to a Binary or Random file
- **THEN** each element is written at its width without a length prefix, including NULs, first index fastest
- **AND** code page 1252 uses the measured ANSI best-fit conversions
- **AND** only a Random dynamic array prepends its dimension count and reversed dimension counts and lower bounds
- **AND** a Random record too short raises 59 without writing

#### Scenario: Binary Get reads into existing bounds
- **WHEN** Get reads a Binary file into an allocated fixed String array
- **THEN** it reads only the existing elements at their declared width
- **AND** bytes past EOF become NULs, replacing the previous contents
- **AND** EOF is False after reading exactly the file length and True after reading past it

#### Scenario: Random Get retains the target width
- **WHEN** Get reads a Random record into a dynamic fixed String array
- **THEN** the descriptor replaces its bounds, whether previously allocated or not
- **AND** elements use the target's own width and the array remains dynamic

### Requirement: LSet and RSet put text at one end of a String and keep its length
`LSet` and `RSet` SHALL write the value's text, as `CStr` gives it, to the left or the right of any String or Variant variable, array
element or Type's field, padded with spaces or cut to the target's own length. Null, as the value or in the target, SHALL be 94, an
Error value or an array 13, and an object with no default member 438, each leaving the target as it was. The value SHALL be worked
out before the target's subscripts, as p-code does. Measured on vb6.exe SP6
([#8404](https://github.com/hexide-io/HexIDE/issues/8404), [#2517](https://github.com/hexide-io/HexIDE/issues/2517)).

#### Scenario: An element of an array of Types
- **WHEN** `recs(1).Name` holds `"abcdef"` and `RSet recs(1).Name = 12.5` runs
- **THEN** it holds `"  12.5"`

#### Scenario: A target that isn't text
- **WHEN** the target is a number, a Date or a Boolean
- **THEN** the statement raises VB6's compile error, "LSet allowed only on strings and user-defined types" or "RSet allowed only on
  strings"

### Requirement: LSet between plain-data user-defined types

The interpreter SHALL execute `LSet target = source` between plain-data UDT variables, array elements and fields by
copying the smaller in-memory size and preserving the target tail, using the layout and encodings
measured in [#2518](https://github.com/hexide-io/HexIDE/issues/2518) (native and p-code, including
measuring PR #4241).

#### Scenario: Fields follow the measured in-memory layout
- **WHEN** a UDT is copied
- **THEN** fields retain declaration order and align to their size capped at four bytes
- **AND** Integer and Boolean align to two, and fixed Strings store UTF-16 code units inline
- **AND** fixed arrays lie inline, a nested UDT is a record of its own, aligned to its largest field and with its size
  rounded up before the next field, each UDT size rounds up to its largest alignment, and padding starts zero
- **AND** copied padding remains available to subsequent LSet operations
- **AND** numbers use little-endian encodings, including Currency's scaled 64-bit integer and Date's Double serial

#### Scenario: A short source preserves the target tail
- **WHEN** a three-Long target holding 7, 8, 9 receives a one-Long source holding 5
- **THEN** the target holds 5, 8, 9

#### Scenario: Pointer-containing UDTs are refused at execution
- **WHEN** either UDT contains a variable String, Variant, dynamic array or Object
- **THEN** the executed statement raises error 13

#### Scenario: Noncanonical Boolean bits cannot be represented
- **WHEN** copying bytes would put `01 00` into a Boolean field
- **THEN** the statement explicitly refuses as not implemented rather than normalising the bits

### Requirement: CommonDialog Color follows runtime binding
The interpreter SHALL return a Long for early-bound CommonDialog Color reads and an unsigned Automation Long
(VarType 19) through Object or Variant, using the measured conversions and assignment rows in
[#4513](https://github.com/hexide-io/HexIDE/issues/4513) (oracle PR #4508). It SHALL retain explicit refusals for
unmeasured unsigned numeric uses. CallByName SHALL use this same late-bound path (#4520).

#### Scenario: The same system colour is read through different bindings
- **WHEN** Color is `&H80000005`
- **THEN** an early-bound Double store receives -2147483643, while a late-bound Double store receives 2147483653
- **AND** a late-bound Long store or CLng wraps to -2147483643

#### Scenario: Minus one is assigned through different bindings
- **WHEN** the Integer -1 is assigned to Color
- **THEN** early binding raises 380 and late binding raises 6, leaving Color unchanged

#### Scenario: Unsupported Automation operations are measured
- **WHEN** TypeName, addition, multiplication or equality uses a late-bound Color
- **THEN** error 458 is raised
- **AND** IsNumeric on that Color is False

### Requirement: A running form and PictureBox own their coordinate system

The interpreter SHALL expose ScaleMode as Integer and ScaleLeft, ScaleTop, ScaleWidth and ScaleHeight as
Single on each running plain form and PictureBox, initialized from the saved scale. Setting an origin or extent
SHALL select User mode; selecting mode 0 SHALL retain the current mapping, and modes 1–7 SHALL map the
client area in the chosen unit. Child positions SHALL use their container’s mapping, with assigned positions
retained as whole twips rounded half to even. Left and Top SHALL use the signed unit and origin; Width and
Height SHALL use the unit’s magnitude even in flipped user scales. Negative CommandButton sizes SHALL still
raise 380 from a property assignment and 5 from Move, before anything moves (issue #990 round-2 measurements).
Form and PictureBox mouse coordinates SHALL use the object’s
own mapping; other controls retain their existing mouse units. A form resize SHALL retain the size
of a user unit. A placed UserControl SHALL own the same coordinate properties, Scale statement and conversions,
initialized from its saved scale over its child canvas. Its saved child positions SHALL remain twips even when
its .ctl declares pixels. A form, PictureBox or UserControl saved in User mode with no extents or origins
SHALL use one twip per unit and zero origins. Scale members through an Object holding a UserControl’s Me
or its placed extender SHALL raise 438 without changing the scale. Set of the bare UserControl base-class name SHALL raise
"Invalid use of base class name" as the statement runs; other uses of that name as a value retain their behaviour.
A PictureBox resize SHALL retain origins and units per twip on each axis; an unchanged dimension SHALL retain
its extent (oracle PR #5212). A UserControl SHALL draw on itself as a borderless PictureBox of its size does (#5515, measured).

The interpreter and bundled LSP grammars SHALL parse the bare and qualified Scale statement with either
two points or no arguments. ScaleX and ScaleY SHALL default from HiMetric to the current scale, returning
Single lengths. Container-position/container-size units and vbUser outside a user scale SHALL raise 5.
The measured metric factor and its accepted last-place precision difference are recorded in
[#990](https://github.com/hexide-io/HexIDE/issues/990); the other values come from the
[coordinate oracle](../../../docs/vb6-fidelity-oracle/the-coordinate-system-scalemode-scale-scalex-and-scaley.md).

Late-bound Scale, ScaleX and ScaleY SHALL use a plain form's or PictureBox's mapping; TextBox and UserControl
extenders SHALL raise 438. Other objects SHALL retain their existing behaviour. Zero conversion arguments
SHALL raise "Argument not optional" early-bound; four or more on either axis SHALL raise "Wrong number of
arguments or invalid property assignment" as execution reaches the statement. Late-bound invalid counts
SHALL raise 450, "Wrong number of arguments or invalid property assignment". Centimetre PictureBox Line
endpoints SHALL load as whole twips using the approved factor, with the one-Single-step X1/Y1 difference the maintainer accepted with #990's factor.
The centimetre precision and binding rows are measured in [#4693](https://github.com/hexide-io/HexIDE/issues/4693)
(oracle PR #5514). A Line on a form or in a PictureBox SHALL read its ends as Singles in the container's current
ScaleMode, User included, adding the container's ScaleLeft and ScaleTop. A write SHALL take the origin off and
store whole twips. The saved scale SHALL be used to convert the saved ends to twips at load. These rows are
measured in [#5530](https://github.com/hexide-io/HexIDE/issues/5530).
When loading a Line saved on a User-scale form or PictureBox, the runtime SHALL subtract the saved origin and
multiply each endpoint coordinate by the client twips per unit on its axis, including on an axis with a negative
extent. It SHALL work the quotient and the product in Single precision, use one twip per unit on an axis with
no saved extent, and round the result to whole twips, half to even. Explicitly saved zero extents, a container
with no client area and other unmeasured Line modes SHALL remain refused.
[SP6 measurements for #7556](../../../docs/vb6-fidelity-oracle/the-line-control.md#a-line-saved-in-a-container-with-a-user-scale-2026-12-22-7556-make-native-and-p-code-sp6).

#### Scenario: A shown ordinary form minimizes and restores

- **WHEN** code or the window system minimizes a shown ordinary form in a fixed ScaleMode
- **THEN** the form SHALL raise one Resize in state 1, with Width and Height of 2400 and 420 twips, and ScaleWidth and
  ScaleHeight both 0
- **AND** property reads SHALL continue to return those values while the form is shown, minimized and in a fixed ScaleMode
- **AND** restoring to state 0 SHALL return all four properties to their former values during Resize and afterwards
- **AND** the minimized readings SHALL leave the client dimensions used for layout intact

The [sizes](../../../docs/vb6-fidelity-oracle/a-forms-resize-activate-and-deactivate.md#minimised-maximised-and-restored-on-five-border-styles-2026-12-22-8008-make-native-and-p-code-sp6) were measured with VB6 SP6.
User scales, MDI forms and hidden minimized forms keep their previous readings under [#8008](https://github.com/hexide-io/HexIDE/issues/8008).
For an MDI form that differs from VB6, which reads a scale of 0 by 0
([measured](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md), [#7725](https://github.com/hexide-io/HexIDE/issues/7725)).

#### Scenario: A pixel-saved UserControl
- **WHEN** a 2400 by 1800 twip UserControl is saved in pixel mode with a Label at 10, 20, 40 by 17
- **THEN** its scale reads 160 by 120 and the Label reads 0.6666667, 1.333333, 2.666667 by 1.133333
- **AND** selecting twips reads the saved Label numbers unchanged

#### Scenario: An upward user scale

- **WHEN** a form executes `Scale (0, 100)-(10, 0)`
- **THEN** ScaleMode is 0, ScaleLeft is 0, ScaleTop is 100, ScaleWidth is 10 and ScaleHeight is -100
- **AND** a later bare Scale returns the form to its client-area twip mapping

#### Scenario: Invalid scales leave the mapping intact

- **WHEN** a program sets an invalid ScaleMode or a zero ScaleWidth/ScaleHeight
- **THEN** the interpreter raises 380
- **WHEN** a Scale statement supplies a zero extent
- **THEN** it raises 11 and retains the previous scale

### Requirement: UDT parameters declared ByVal are refused

The interpreter SHALL refuse a call to a Sub, Function or Property whose non-Optional parameter is declared ByVal with a UDT type, using `VBCompileErrorException("User-defined type may not be passed ByVal")`, as the call binds its parameters. vb6.exe refuses the build instead, even when the procedure is never called (measured, [#4673](https://github.com/hexide-io/HexIDE/issues/4673)); deciding that `As T` names a Type is binding, which the pre-pass does not do, so the refusal comes at the call. Declare, Event and Optional signatures SHALL retain their existing behaviour.

#### Scenario: A call to a procedure with a ByVal UDT parameter
- **WHEN** a statement calls a procedure that takes a UDT ByVal
- **THEN** the statements before the call SHALL have run
- **AND** the call SHALL raise "User-defined type may not be passed ByVal"

#### Scenario: A procedure with a ByVal UDT parameter that is never called
- **WHEN** a module declares a procedure that takes a UDT ByVal, and nothing calls it
- **THEN** the module SHALL load and run, unlike in VB6
- **AND** the difference SHALL be recorded as a missing error on a path never taken

### Requirement: Procedure slots use the resolved library scalar type

A scalar parameter, Function result or Property Get result declared as an in-box Enum or stdole scalar
alias SHALL use the same library type resolution as `Dim`. Project Enums take precedence. The slot
SHALL start at its type's default and use ordinary scalar conversion. See the VB6 SP6 native and p-code
measurements in [#7994](https://github.com/hexide-io/HexIDE/issues/7994).

#### Scenario: Omitted typed argument

- **WHEN** an Optional parameter declared `As VbCompareMethod` is omitted
- **THEN** the parameter SHALL be Long 0 and `IsMissing` SHALL be False
- **AND** an explicit default of `vbTextCompare` SHALL supply Long 1

#### Scenario: Values convert to the type named in the signature

- **WHEN** 2.6 is passed ByVal or assigned to the return name
- **THEN** the value SHALL convert at the call or at the assignment, respectively
- **AND** the measured declarations `OLE_COLOR`, `OLE_XPOS_CONTAINER`, `FONTBOLD`, `FONTSIZE` and `FONTNAME` SHALL give Long 3, Single 2.6, Boolean True, Currency 2.6 and String "2.6" in the measured locale
- **AND** "abc" SHALL raise 13 for those numeric and Boolean declarations and remain "abc" for `FONTNAME`

#### Scenario: A project lacks the OLE Automation reference

- **WHEN** a procedure's scalar declaration names a stdole type in a project without that reference
- **THEN** the interpreter SHALL apply the same reference check as `Dim` when the procedure is called
- **AND** the existing `Dim` reference check SHALL refuse `OLE_COLOR` and `OLE_HANDLE` and accept
  `OLE_XPOS_PIXELS`. VB6 refuses all three names without the reference.

### Requirement: DefObj variables read members late-bound

An object variable typed by `DefObj` SHALL use the `As Object` member-read view, whether it is
declared with `Dim` or created on first use. See [#7994](https://github.com/hexide-io/HexIDE/issues/7994).

#### Scenario: Arithmetic on an Integer member

- **GIVEN** a `DefObj` variable holds a class instance whose Integer member `P` is 5
- **WHEN** the interpreter evaluates `o.P * 7000`
- **THEN** the result SHALL be Long 35000

### Requirement: Graphics keywords as scalar Type member names

Both grammars SHALL accept `Scale`, `Circle` and `PSet` as names of explicitly typed scalar
`Type` fields and as dotted member reads. The interpreter SHALL use ordinary field storage and
ByRef aliasing for those members. See the native and p-code measurements in
[#5873](https://github.com/hexide-io/HexIDE/issues/5873).

#### Scenario: A Type field named after a graphics statement
- **WHEN** a Type declares `Scale As Single`, `Circle As Integer` and `PSet As Byte`
- **THEN** `s.Scale`, `Debug.Print s.Circle` and `.PSet` in a With expression SHALL parse
- **AND** a ByRef write to `s.Circle` SHALL update the field

#### Scenario: Leading-dot assignments in With
- **WHEN** a With block targets a record with these fields
- **THEN** both grammars SHALL accept leading-dot assignments to those fields with or without `Let`
- **AND** `.Circle = 5`, `.PSet = 7` and `Let .Scale = 2.5` SHALL store 5, 7 and 2.5 in their fields
- **AND** `.Scale = 1.5`, `.Scale = .Scale + 1` and `.Circle = .Scale * 2` in sequence SHALL leave Scale at 2.5 and Circle at 5

#### Scenario: Graphics keywords in unsupported positions
- **WHEN** either grammar sees `s.Scale = 2.5`, `s.Circle = 5`, `Let s.Scale = 2.5`,
  `Dim Scale As Single` or `PSet(2) As Byte` in a Type
- **THEN** it SHALL report a syntax error

### Requirement: Form and PictureBox drawing at pen width one

The interpreter SHALL execute Cls, PSet, Line, Circle and Point on each form and PictureBox's own surface through its
coordinate system, with the state, syntax, pixels and refusals measured for
[#988](../../../docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md) and
[#990](../../../docs/vb6-fidelity-oracle/the-coordinate-system-scalemode-scale-scalex-and-scaley.md).

#### Scenario: Runtime state and coordinate storage
- **WHEN** a form or PictureBox loads
- **THEN** its bitmap sits behind every control, and drawing state comes from saved values or measured defaults
- **AND** CurrentX/CurrentY are Singles, DrawWidth/DrawStyle/DrawMode/FillStyle Integers, FillColor Long,
  and AutoRedraw/FontTransparent Booleans
- **AND** current positions remain whole twips rounded half to even and keep their physical positions across scale changes
- **AND** they start at 0, 0 in the object's own units, where a saved `ScaleLeft` and `ScaleTop` have that, and `Cls` puts them there again

#### Scenario: Drawing placement follows display scaling and resizing
- **WHEN** a form or PictureBox displays its drawing surface at any render scaling, including after resizing
- **THEN** each bitmap pixel covers one device-independent unit, aligned with the contained controls
- **AND** neighbouring bitmap pixels retain their own colours without smoothing
- **AND** the surface covers the client area while retained pixels keep their positions; Point's pixel rules are unchanged

#### Scenario: Draw on an MDI child
- **WHEN** the program draws on an MDI child during `Form_Load` or after `Show`
- **THEN** drawing SHALL use the child's client area in whole pixels
- **AND** while the child is minimized, drawing SHALL still use its restored client size and keep its `AutoRedraw` picture

[#7435](https://github.com/hexide-io/HexIDE/issues/7435) applies ordinary-form drawing to the child's
[measured client geometry](../../../docs/vb6-fidelity-oracle/an-mdi-form-and-its-child-at-run-time.md) by inference.

#### Scenario: Graphics syntax and unsuitable receivers
- **WHEN** either grammar parses graphics statements
- **THEN** Line, PSet and Circle accept qualified or bare receivers, Step coordinates, short Line, B/BF boxes
  and omitted Circle arguments, and reject the measured invalid syntax
- **AND** Circle/PSet are reserved as variable, Sub and label names, Line/Cls are nonreserved, and Cls: is a label
- **WHEN** a graphics statement runs in a standard module without a suitable object
- **THEN** it reports VB6's compile error as the statement executes; bare Cls remains an undefined Sub

#### Scenario: Later and unmeasured drawing members refuse explicitly
- **WHEN** Cls is used as a value, or Cls or Point has an argument count that isn't measured
- **THEN** execution refuses with NotImplementedException naming #988
- **AND** an unrepresentable saved FillColor refuses instead of silently using black

#### Scenario: PaintPicture puts a picture on a form or a PictureBox
- **WHEN** `PaintPicture` runs with a picture, a place, and any of Width1, Height1, X2, Y2, Width2, Height2 and Opcode
- **THEN** each pixel of the target SHALL be the source pixel VB6 takes for it, stretched, mirrored and cut off at the picture's edges, in
  the target's own scale, and CurrentX and CurrentY SHALL stay
- **AND** the Opcode's third byte SHALL combine the source, what's there, and FillColor where FillStyle is 0. With FillStyle 1 an operation
  that needs a brush SHALL draw nothing
- **AND** an icon SHALL leave its see-through pixels out, and a GIF SHALL paint its see-through colour
- **AND** a size of 0 or that comes down to 0, and an Opcode given with an icon, SHALL raise 5, and an empty picture 481
- **AND** a brush with FillStyle 2 to 7, an icon's inverting pixels and a metafile SHALL refuse with NotImplementedException

#### Scenario: Image is the drawing itself
- **WHEN** a program reads `Image` of a form or a PictureBox
- **THEN** it SHALL be one Picture, the same at each read, that goes on showing what AutoRedraw keeps, over BackColor and the Picture
- **AND** `Cls`, an assignment of BackColor or Picture, and a larger box SHALL start another, while the one a program still holds keeps what it
  showed and its size
- **AND** a Picture assigned from it SHALL be a copy, and `SavePicture` SHALL write it at 24 bits a pixel
- **AND** `PaintPicture` of an object's own Image on itself SHALL draw nothing where AutoRedraw is True

#### Scenario: A Picture lies under the drawing
- **WHEN** a PictureBox shows a picture
- **THEN** `Point` SHALL read the picture's pixels where nothing is drawn over them
- **WHEN** the program assigns its Picture, the same one or Nothing included
- **THEN** everything drawn on it SHALL go, and CurrentX and CurrentY SHALL stay

#### Scenario: A form has a Picture of its own
- **WHEN** a form is saved with a Picture, or a program assigns one, with Set or without
- **THEN** it SHALL show at the form's top left, at its own size, over BackColor and under what's drawn and the controls
- **AND** an assignment SHALL wipe what's drawn and leave CurrentX and CurrentY, and after Set the property SHALL be the same object
- **AND** Nothing and an empty picture SHALL give an empty Picture, a value SHALL raise 13, and an object that's no picture 481

These are measured: [PaintPicture and Image](../../../docs/vb6-fidelity-oracle/paintpicture-and-image.md) (#992).

#### Scenario: AutoRedraw keeps a picture independently of the window
- **WHEN** a form or PictureBox draws with AutoRedraw True
- **THEN** it SHALL draw into its kept picture and display that picture
- **WHEN** it draws with AutoRedraw False
- **THEN** only the window SHALL change; Point SHALL read the window until Refresh
- **AND** turning AutoRedraw off SHALL keep the picture
- **WHEN** Refresh runs with no arguments
- **THEN** the window SHALL reset to the kept picture and only that object's Paint SHALL run before the next statement if AutoRedraw is False
- **AND** with AutoRedraw True no Paint SHALL run
- **AND** Refresh used as a value SHALL refuse explicitly with #991, and CallByName Refresh on a form or PictureBox SHALL refuse with #991 and #7723, pending measurement of their results

#### Scenario: Point and drawing follow the kept picture's bounds

- **WHEN** an ordinary form draws with AutoRedraw True
- **THEN** it SHALL keep pixels up to the screen size in VB pixels or the current client size where larger, and display the part within the client
- **AND** a shrink SHALL preserve kept marks for later growth
- **WHEN** a PictureBox draws with AutoRedraw True
- **THEN** it SHALL keep its largest client width and height since the picture was first kept, and discard marks past that extent
- **AND** Cls and Picture assignment SHALL preserve that extent
- **WHEN** Point reads either kept picture
- **THEN** it SHALL round to the nearest pixel, half to even, and return Long -1 outside that extent
- **WHEN** Cls runs or BackColor changes while either picture is kept
- **THEN** it SHALL paint the whole kept surface with the background colour, including the part outside the client
- **AND** a PictureBox's BackColor SHALL do so at every assignment, the colour it already has included, with AutoRedraw on or off
- **AND** an ordinary form's BackColor SHALL wipe its drawing when the colour changes, with AutoRedraw on or off, and keep it when it doesn't
- **AND** a PictureBox's Picture SHALL show again where Cls or BackColor wiped the drawing over it
- **AND** neither SHALL raise Paint, and BackColor SHALL leave the current position as it was
- **AND** drawing beyond the client SHALL keep the current hDC valid until the client changes size or another existing retirement rule applies

The [drawing oracle](../../../docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md#where-point-reads--1)
and [#7862](https://github.com/hexide-io/HexIDE/issues/7862) record the edge and resize measurements. The clear
outside the client is inferred from the points measured after growth. BackColor over existing marks was
measured on 2026-12-23, on a form and a PictureBox, each with AutoRedraw on and off.
The effect of Cls or Picture assignment on the retained extent of a shrunken PictureBox was also unmeasured.

#### Scenario: Paint follows measured visibility and growth changes
- **WHEN** a form first shows
- **THEN** Resize SHALL run once synchronously, followed by posted Activate, form Paint and visible PictureBox Paint
- **AND** a native startup size report that only rounds the assigned dimensions by less than one device pixel per axis SHALL raise no second Resize ([#5512](https://github.com/hexide-io/HexIDE/issues/5512))
- **WHEN** a form shows after Hide or restores from minimized
- **THEN** form Paint and visible PictureBox Paint SHALL be posted, after Resize on restore
- **WHEN** a form's client area grows by a native resize or code size assignment
- **THEN** its Paint SHALL be posted after Resize; a pure shrink or position-only Move SHALL raise no Paint
- **WHEN** a control is hidden, or a PictureBox is shown or grows on a shown form
- **THEN** form Paint, or that PictureBox's Paint respectively, SHALL be posted
- **AND** a PictureBox size change SHALL raise Resize synchronously even before Show ([#9117](https://github.com/hexide-io/HexIDE/issues/9117))
- **AND** AutoRedraw True SHALL suppress that object's Paint on all these paths
- **AND** drawing, Cls, Caption and BackColor SHALL raise no Paint
- **AND** these posted Paints SHALL retain window drawing; exposure by another application SHALL neither raise Paint nor discard drawing

These #991 scenarios use the [drawing oracle's console measurements](../../../docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md).
Retaining drawing for posted Paint, and ignoring other applications' exposure, are the issue's explicit fidelity decisions.
The conflicting AutoRedraw-toggle Paint sequences and Cls's effect on each layer remain unpinned.

#### Scenario: Code changes a PictureBox or Label during Load or after Show
- **WHEN** code changes a PictureBox's Width and Height separately
- **THEN** each change SHALL raise Resize, while a single Move changing both SHALL raise it once
- **WHEN** code assigns Picture, even the same picture again or Nothing on an empty box
- **THEN** Change SHALL run after any AutoSize Resize ([#9119](https://github.com/hexide-io/HexIDE/issues/9119))
- **WHEN** code assigns a Label's Caption, including through its default property
- **THEN** Change SHALL run before the next statement only if the text differs ([#9118](https://github.com/hexide-io/HexIDE/issues/9118))
- **AND** loading the saved caption or picture SHALL raise no Change

#### Scenario: Drawing and readback use distinct rounding paths
- **WHEN** a form draws PSet (7.5, 7.5) in twips
- **THEN** the point is kept at 8 twips and lights pixel (1, 1)
- **AND** Point(7.5, 7.5) reads pixel (0, 0), which is still the background

#### Scenario: Lines, boxes and clearing
- **WHEN** a pixel-scale form draws Line (10, 10)-(20, 10)
- **THEN** pixels 10 through 19 are drawn and pixel 20 is excluded
- **AND** a B or BF box includes its far corner; B with FillStyle 0 fills its interior with FillColor
- **WHEN** Cls runs
- **THEN** the surface is cleared to BackColor and the current position returns to zero in the default twip scale

#### Scenario: Full circles and ellipses at pen width one
- **WHEN** a form or PictureBox draws a full Circle with equal-sized x/y scale units
- **THEN** its outline and solid FillStyle-0 fill match the 12 full-circle Point grids measured in `docs/vb6-fidelity-oracle/circles-arcs-sectors-and-thick-pens-pixel-by-pixel.md`
- **AND** zero radius draws nothing, aspect zero draws one inclusive row, negative aspects use their magnitude, and the radius is the longer half-axis
- **AND** fractional centres use the drawing statement's whole-twip conversion, CurrentX/Y end at the centre, and Step counts from the previous position
- **AND** the edge uses the method colour conversion or ForeColor, with FillColor inside
- **WHEN** a radius is negative or either angle has magnitude above 2π
- **THEN** error 5 is raised before drawing; the current position after an error is not specified by these measurements
- **AND** an angle left out SHALL be 0

#### Scenario: Pens, dashes, hatches, modes and arcs
- **WHEN** Line, PSet or Circle draws with any DrawWidth, DrawStyle, DrawMode and FillStyle, on a form or a PictureBox
- **THEN** it SHALL light the pixels the [measured rules](../../../docs/vb6-fidelity-oracle/pens-dashes-hatches-and-arcs-pixel-by-pixel.md) give, worked
  out in sixteenths of a pixel, and end at the same CurrentX and CurrentY as with a pen one pixel wide
- **AND** a dash SHALL run on round a box, a curve and its radii, and a pen wider than one pixel SHALL draw solid
- **AND** an arc whose two ends are one pixel, its start the smaller angle, SHALL be that pixel, and such a sector its radius alone
- **AND** a circle SHALL be round in any scale, its radius counted in the units across
- **WHEN** a program assigns FontTransparent
- **THEN** the gaps of dashes and hatches SHALL show what's beneath, or BackColor, by the new value only from the next Cls, assignment of
  BackColor or switching on of AutoRedraw

#### Scenario: Drawing through an Object, a Variant or a Control
- **WHEN** Line, PSet or Circle runs late-bound
- **THEN** its arguments SHALL be read first, and it SHALL then draw on a form or a PictureBox
- **AND** Nothing SHALL raise 91, a value that's no object 424, and an object without the method 438

#### Scenario: Overflow preserves the current position
- **WHEN** PSet or Line receives a coordinate that overflows a Long in twips
- **THEN** error 6 is raised without changing either current coordinate
- **AND** Point returns Long -1 at the two measured outside points, but raises 6 for Point(1E+30, 0)

### Requirement: Date and Time statements convert before denying clock changes

The interpreter SHALL evaluate `Date`, `Date$`, `Time` and `Time$` assignment operands before
raising the measured conversion error or error 70. It SHALL never change the host clock, even
elevated (deliberate divergence from VB6, the maintainer's decision of 2026-11-24 on #4681: no opt-in without a
serious use case). Measurements: #4681 and
[#4733](https://github.com/hexide-io/HexIDE/issues/4733), SP6 native and p-code, measurement PR #4777,
[#7557](https://github.com/hexide-io/HexIDE/issues/7557), measurement PRs #7682 and #7716, and
[#7696](https://github.com/hexide-io/HexIDE/issues/7696) with its [oracle rows](../../../docs/vb6-fidelity-oracle/the-date-and-time-statements.md).

#### Scenario: Scalar conversion precedes permission
- **WHEN** a clock statement receives Integer, Long, Byte, Single, Double, Currency, Decimal, Boolean, Empty, Error, Null, Missing, an unsigned Automation Long, a LongLong or an array
- **THEN** it raises error 13
- **WHEN** it receives a Date or a convertible String, including the measured boundary dates
- **THEN** it raises error 70 without changing the host clock
- **AND** String `"1/1/10000"` or `"25:00"` raises error 13
- **WHEN** the operand is an odd-byte String, directly or from a default member
- **THEN** its complete characters are converted under the same rule, ignoring the final lone byte

#### Scenario: An object operand
- **WHEN** the object holds Nothing
- **THEN** it raises error 91
- **WHEN** a class has no default member
- **THEN** it raises error 438
- **WHEN** a class default member returns a Date or a convertible String, including through an As Object variable
- **THEN** the member is read once and the statement raises error 70
- **WHEN** a class default member returns any other type, including an object
- **THEN** it raises error 13 after one default member read
- **WHEN** the operand is a Form with no declared default or a Collection
- **THEN** it raises error 450

#### Scenario: A control operand
- **WHEN** the operand is a control, early- or late-bound
- **THEN** it SHALL read the control's default member once and raise error 70 for a Date or convertible String, or error 13 otherwise
- **WHEN** the control's default member read is unsupported
- **THEN** it SHALL propagate that read's refusal
- **WHEN** the operand is a control after `Controls.Remove`
- **THEN** it raises error 735

#### Scenario: A whole user-defined Type
- **WHEN** a clock statement receives a whole user-defined Type
- **THEN** it SHALL raise the compile error "Only user-defined types defined in public object modules can be coerced to or from a variant or passed to late-bound functions" as the statement runs, outside the program's `On Error` handler

#### Scenario: A class default member with no supplied arguments
- **WHEN** the default member requires an argument
- **THEN** it SHALL raise error 449 before invoking the member
- **WHEN** the default member takes only Optional arguments
- **THEN** it SHALL invoke the member once with no arguments
- **WHEN** the invoked default member is a Sub and completes
- **THEN** the clock statement SHALL raise error 13

### Requirement: Running menu bars wrap in the host menu font
A running form's in-window menu bar SHALL measure displayed captions in the host menu font, adding 14 pixels per item,
and SHALL put an item on the next row when it would leave fewer than 7 pixels spare in the client width.
The first item on a row SHALL remain there even when wider than the client. The bar SHALL draw those same
rows and item widths, with a height of 19n + 1 pixels for n rows, before Form_Load.
A Width assignment SHALL re-wrap inside the statement, preserving Height and raising one Resize with the
new ScaleHeight. A change to the top-level menus that changes the row count SHALL take effect at the next
message, as the bar's coming or going does, with one Resize, and none when the count is unchanged by then
([oracle PR #5001](https://github.com/hexide-io/HexIDE/pull/5001)). Measured rules: [#4978](https://github.com/hexide-io/HexIDE/issues/4978),
oracle PRs [#4977](https://github.com/hexide-io/HexIDE/pull/4977) and [#4985](https://github.com/hexide-io/HexIDE/pull/4985).
Where an item breaks follows the host font, as VB6's follows the desktop font.

The in-window bar SHALL paint white independently of the form's `BackColor`, as measured on ordinary forms in
VB6 SP6 on Windows 10 ([oracle PR #7283](https://github.com/hexide-io/HexIDE/pull/7283)).

#### Scenario: A Width assignment unwraps the bar
- **GIVEN** the measured Form3 with console caption widths and two menu rows
- **WHEN** Width increases by 3000 twips
- **THEN** ScaleHeight reads 3705 and Height remains 4440 inside the statement and its one Resize
- **AND** narrowing it by 3000 restores ScaleHeight 3420 and two drawn rows

#### Scenario: Hiding a menu unwraps the bar at the next message
- **GIVEN** measured Form3 at 196 pixels wide with Foxtrot hidden and two menu rows
- **WHEN** Echo is hidden
- **THEN** ScaleHeight remains 3420 until DoEvents, then reads 3705 with one Resize
- **AND** Height remains 4440 and the drawn bar has one row

#### Scenario: Reversing a row change before delivery
- **GIVEN** measured Form3 at 196 pixels wide with Foxtrot hidden and two menu rows
- **WHEN** Echo is hidden and shown again before DoEvents
- **THEN** ScaleHeight remains 3420, Height remains 4440, and no Resize is raised
- **AND** the drawn bar still has two rows after delivery

### Requirement: Type arrays and array fields execute the measured remaining cases

The interpreter SHALL read and write Type arrays and Type array fields in the packed order measured
in [#4925](https://github.com/hexide-io/HexIDE/issues/4925), native and p-code agreeing. Dynamic array
fields SHALL carry a descriptor in Binary and Random files. A Random Get into an unlocked dynamic Type array
SHALL install descriptor bounds before reading its elements, including when a short record raises 59.

#### Scenario: Get into a locked dynamic Type array
- **WHEN** Binary or Random Get targets a dynamic Type array locked by a ByRef element
- **THEN** it SHALL raise 10 and preserve the array's bounds and elements, as measured in [#7008](https://github.com/hexide-io/HexIDE/issues/7008)
- **AND** Random Get SHALL read the record and advance to the next record before raising 10 (L1)
- **AND** in the measured Binary cases, Seek SHALL report LOF + 1 with an explicit position (L2, L5, L10, L11 and L13) or stay unchanged with an omitted position (L12 and L14)

#### Scenario: Array fields round-trip
- **WHEN** a Type containing fixed or dynamic array fields is written and read
- **THEN** its elements retain their measured values and dynamic fields take descriptor bounds
- **AND** Binary reads past EOF zero-fill, while a Random Put exceeding the record raises 59 without writing
- **AND** object array fields report the object-reference compile error

#### Scenario: Binary or Random Get replaces an Integer array field held ByRef
- **WHEN** Get reads a Type whose dynamic Integer array field has an element passed ByRef
- **THEN** the record SHALL replace the field's bounds and elements, as measured in [#7008](https://github.com/hexide-io/HexIDE/issues/7008) (L3 and L4)

#### Scenario: Indexed Type fields passed ByRef
- **WHEN** a ByRef Integer argument names an element of a Type's array field or a field of an element in an array of Types, including through `With`
- **THEN** stores through the parameter SHALL update the named storage during the call
- **AND** the targets in [oracle PR #7042](https://github.com/hexide-io/HexIDE/pull/7042) SHALL each read back 7

#### Scenario: A whole Type array field passed ByRef
- **WHEN** a Type's array field is passed to a matching ByRef array parameter in the cases measured in [#8045](https://github.com/hexide-io/HexIDE/issues/8045)
- **THEN** the parameter SHALL share the field without locking its array
- **AND** stores, ReDim and Erase through the parameter SHALL reach the field
- **AND** ReDim through the parameter of a fixed field SHALL raise 10 without changing the field's bounds or elements

#### Scenario: The array field changes during the call
- **GIVEN** a parameter sharing a direct array field such as `R.D`, as measured in [#8045](https://github.com/hexide-io/HexIDE/issues/8045)
- **WHEN** the callee replaces the array directly or assigns `R = Q`
- **THEN** the parameter SHALL read and write the replacement array
- **AND** an element store through the parameter after the callee erases the field SHALL raise 9

#### Scenario: Lazy Collection array fields
- **WHEN** a Type has a fixed or dynamic Collection array field declared As New
- **THEN** reading an untouched element creates its instance and reading after Set Nothing creates a fresh instance
- **AND** copying the Type shares created instances while untouched elements remain independent
- **AND** ReDim Preserve keeps surviving instances and Erase frees a dynamic field

#### Scenario: Field bounds and object element constraints
- **WHEN** a Type array field has inverted literal or Const-resolved bounds
- **THEN** it reports "Range has no values"
- **AND** StdFont, TextBox and Control array fields start Nothing and check the measured Set constraints
- **AND** an undeclared array field type reports "User-defined type not defined"

#### Scenario: Arguments on Type fields
- **WHEN** Integer or String fields receive arguments
- **THEN** they report "Expected array"
- **AND** Variant fields holding arrays support successive index groups
- **AND** indexed Lets on the measured Variant/Object fields report 13, 91, 438, 451 or 344 as applicable

#### Scenario: An indexed Let through an Object field holding a Collection
- **WHEN** `u.o(1) = 9` executes and the Type's As Object field `o` holds a Collection
- **THEN** the interpreter SHALL read Item first, raising 5 for an empty Collection or 451 when item 1 exists, as measured in [#5977](https://github.com/hexide-io/HexIDE/issues/5977)

#### Scenario: A Variant field holds an array in a record
- **WHEN** Put writes a Type's Variant field holding an array
- **THEN** the interpreter SHALL write its Variant type tag, array descriptor and elements in Binary and Random files
- **AND** Get SHALL replace the field with the tagged value, including when a scalar replaces an array or an array replaces Empty

#### Scenario: Additional arguments on Type fields
- **WHEN** a Type field receives arguments in the cases measured on 2026-12-14 in [#4925](https://github.com/hexide-io/HexIDE/issues/4925)
- **THEN** the interpreter SHALL report "Expected array" on the measured scalar and nested Type uses
- **AND** an indexed Let on a Variant field SHALL report the measured error or call the held class's default Property Let
- **AND** a Variant field holding an array SHALL report 9 on a Let with empty parentheses

#### Scenario: Measured stdole alias fields
- **WHEN** a Type has a fixed or dynamic array field of OLE_COLOR, OLE_HANDLE, OLE_XPOS_CONTAINER, OLE_OPTEXCLUSIVE, FONTNAME or FONTSIZE
- **THEN** element stores SHALL coerce to the alias's scalar type
- **AND** Len SHALL count 4 bytes per measured alias field or fixed element, and LenB SHALL count the underlying scalar bytes for the measured same-alias records
- **AND** Put of a Type with the measured alias fields SHALL report the object-reference compile error

### Requirement: Desktop form menus use the macOS menu bar

On macOS, a running desktop form with an Avalonia Window SHALL mirror its existing VB menu tree into
that window's NativeMenu, keeping the hidden in-window tree for program reads, arrays and shortcuts.
The form SHALL select this mode once at load time. Other hosts and platforms SHALL retain their
in-window menus. The window SHALL omit the menu strip's height and the bar's 300 twips from its frame
and position. A BorderStyle 0 form with a visible top-level menu SHALL still get Fixed Single's frame
and caption bar, as it does with the in-window bar ([#5103](https://github.com/hexide-io/HexIDE/issues/5103)).
Top-level menu visibility changes SHALL NOT alter its frame or raise Form_Resize in this mode.
Native menu items SHALL reflect shown captions, Enabled, Visible and Checked; separators SHALL be
omitted while hidden and restored in order when shown. Array Load and Unload SHALL update the mirror
in order. Top-level items without children SHALL have empty native submenus. Native Click SHALL
raise the existing menu Click with its array Index, and a submenu's Opening SHALL raise its
holding menu's Click from a job posted to the UI dispatcher, only if that submenu has not raised Closed
before the job runs ([#5379](https://github.com/hexide-io/HexIDE/issues/5379)); NeedsUpdate alone, which AppKit also raises when it searches the menus for a key equivalent,
SHALL raise no Click. Native items SHALL have no Gesture; the existing window shortcut chain SHALL
remain responsible for shortcut dispatch. Measured platform rules: [#5011 K1–K14](https://github.com/hexide-io/HexIDE/issues/5011#issuecomment-7031789606)
and [K15–K18](https://github.com/hexide-io/HexIDE/issues/5011#issuecomment-7034162303);
implementation scope: [#5065](https://github.com/hexide-io/HexIDE/issues/5065).

#### Scenario: A menu enables an item during its native submenu open
- **GIVEN** a desktop form using the system menu bar with a disabled submenu item
- **WHEN** the holding native submenu raises Opening and remains open until the posted dispatcher job runs
- **THEN** its menu Click enables that same native item during the open
- **AND** no in-window menu strip appears

#### Scenario: An accessibility read or Help search closes before dispatch
- **WHEN** a native submenu raises Opening then Closed before the posted dispatcher job runs
- **THEN** its holding menu raises no Click

#### Scenario: Two opens each post a Click
- **WHEN** a native submenu raises Opening twice without Closed before the dispatcher jobs run
- **THEN** its holding menu raises two Clicks

#### Scenario: A borderless menu form keeps its frame with the system menu bar
- **GIVEN** a BorderStyle 0 desktop form with a 2520 by 2520 twip client and a visible top-level menu, using the system menu bar
- **WHEN** it loads
- **THEN** Width, Height, ScaleWidth and ScaleHeight read 2610, 2955, 2520 and 2520
- **AND** its window has a caption bar

### Requirement: SavePicture writes measured picture layouts

The interpreter SHALL execute positional and named `SavePicture Picture, FileName` statements for the
VB6 SP6 layouts recorded in [#992](https://github.com/hexide-io/HexIDE/issues/992#issuecomment-7094565387)
and [oracle PR #6642](https://github.com/hexide-io/HexIDE/pull/6642).
The picture SHALL choose the output format regardless of the destination extension. Unmeasured picture
layouts, conversions and unmeasured write failures SHALL raise a not-implemented refusal naming #992,
with the WMF refusal tracked under #6526.

#### Scenario: Saving a bitmap or JPEG
- **WHEN** SavePicture receives an uncompressed bottom-up 8-, 24- or 32-bit BMP with a 40-byte DIB header and a full 256-entry table for 8-bit
- **THEN** it writes the measured BMP header and preserves the source pixels and indexed palette, clearing palette reserved bytes and dropping the fourth pixel byte for 32-bit sources

#### Scenario: Saving a JPEG
- **WHEN** SavePicture receives a JPEG picture
- **THEN** it writes a 24-bit BMP of the decoded pixels, which for the measured fixture are VB6's output byte for byte

#### Scenario: Saving the measured GIF shape
- **WHEN** a GIF has one full-canvas image at 0,0, a 256-entry global table, only one preceding Graphic Control Extension, no local table or interlacing, and an unused transparent index
- **THEN** SavePicture writes an 8-bit BMP with the original indexes and global table order, clearing the transparent entry
- **AND** other GIF shapes refuse before writing the destination

#### Scenario: Saving an icon
- **WHEN** the source is an icon containing one 32 by 32 image
- **THEN** SavePicture clears the directory entry's reserved byte
- **AND** for a 4-bit DIB it clears the directory planes and bit count, writes Windows' measured 16-colour palette and re-indexes the pixels by exact colour
- **AND** a 4-bit pixel using a colour outside that palette makes the save refuse before writing
- **AND** selecting one image while loading a multi-image icon does not make that source a supported save layout

#### Scenario: Saving a metafile
- **WHEN** SavePicture receives an EMF loaded in the measured layout
- **THEN** it writes the original bytes as measured in [PR #6643](https://github.com/hexide-io/HexIDE/pull/6643)
- **WHEN** it receives a WMF
- **THEN** it refuses before writing the destination (#6526)

#### Scenario: Saving a cursor picture
- **WHEN** the picture came from a supported cursor whose selected image is 32×32
- **THEN** SavePicture writes a 766-byte 4-bit icon with Windows' measured 16-colour palette, zero directory planes and bit count, and the monochrome pixels and AND mask

#### Scenario: Empty picture and missing folder
- **WHEN** an empty picture is saved
- **THEN** error 380, "Invalid property value", is raised without a file
- **WHEN** a picture is saved to a missing folder
- **THEN** error 76 names the path as supplied, without a file

#### Scenario: An existing destination
- **WHEN** a plain destination already exists
- **THEN** SavePicture truncates and rewrites it in place with the same bytes as a new file, preserving creation time and updating last-write time and the Windows Archive attribute
- **AND** this follows the SP6 overwrite measurements in [#992](https://github.com/hexide-io/HexIDE/issues/992) (2026-11-23)

#### Scenario: A protected existing destination
- **WHEN** the existing destination is read-only, or hidden on Windows
- **THEN** error 75, "Path/File access error: '<path>'", names the path exactly as passed, including relative components
- **AND** the file's bytes, creation time, last-write time and attributes remain unchanged

### Requirement: CommandButton Style is readable and cannot be assigned at run time

A CommandButton’s Style SHALL read as Integer 0 (Standard) or 1 (Graphical). Assigning Style SHALL
raise 382, "'Style' property cannot be set at run time", and leave Style unchanged. Standard SHALL
paint the button-face system colour regardless of stored BackColor; Graphical SHALL paint BackColor.

#### Scenario: An Object cannot change a Graphical button’s Style

- **GIVEN** an Object holding a Graphical CommandButton
- **WHEN** code assigns its Style to 0 under On Error Resume Next
- **THEN** Err.Number is 382 and Err.Description is "'Style' property cannot be set at run time"
- **AND** Style remains Integer 1

#### Scenario: Direct assignment uses the interpreter’s execution policy

- **WHEN** code directly assigns `Command1.Style = 1`
- **THEN** the interpreter raises the same 382 when the statement runs
- **AND** VB6’s compile-time rejection is documented as a difference in evaluation point

#### Scenario: Code sets a Standard button’s BackColor

- **WHEN** code assigns BackColor on a Standard button
- **THEN** it keeps painting the button face and reads back the assigned BackColor
- **AND** this follows #913’s decision to share the loaded-colour paint rule, rather than a measurement of that assignment

#### Scenario: CallByName reads or tries to change Style

- **WHEN** code asks for Style using VbGet
- **THEN** it SHALL return the stored Integer
- **WHEN** code uses VbLet to assign Style
- **THEN** it SHALL raise 382, “Set not supported at runtime”, and keep the stored value

Authority: [CallByName measurements](../../../docs/vb6-fidelity-oracle/callbyname.md#the-other-intrinsic-controls-vbset-and-a-forms-own-members-through-callbyname-2026-12-22-7569-sp6),
[Style measurements](../../../docs/vb6-fidelity-oracle/a-commandbuttons-style-assigned-from-code-and-painted-in-the-designer.md)
and [loaded runtime paint](../../../docs/vb6-fidelity-oracle/a-form-based-games-runtime-surface.md).

### Requirement: A standalone MDI form runs as a form

A `VB.MDIForm` SHALL run as a top-level form when it is the startup object or when a statement loads it.
The interpreter SHALL use `MDIForm_` for its form events and include it in `Forms` while loaded. Its
outer dimensions SHALL include the sizable form's frame, and its workspace SHALL have a 60-twip inset
per axis. The default `AutoShowChildren` SHALL read True, and `ActiveForm`
SHALL read Nothing while it has no active child. [VB6 SP6 measurements, oracle PR #6569](https://github.com/hexide-io/HexIDE/pull/6569).
The MDI form SHALL take `AutoShowChildren` from the form file on each load, with a saved `0` reading False.
Assigning a Boolean changes how later children load. Other conversions SHALL refuse with #5313 pending measurement.
[VB6 SP6 measurements, oracle PR #7187](https://github.com/hexide-io/HexIDE/pull/7187).

Built-in member lookup SHALL use the measured `_MDIForm` member table for an MDI form. A Form-only
name in its module SHALL follow ordinary bare-name lookup. [VB6 SP6 member measurements, oracle PR #6626](https://github.com/hexide-io/HexIDE/pull/6626).

#### Scenario: Load a standalone MDI form from Sub Main

- **WHEN** the program executes `Load MDIForm1` for the first time
- **THEN** `MDIForm_Initialize` runs before `MDIForm_Load`
- **AND** `Me.Visible` reads False during Load

#### Scenario: Show the loaded MDI form

- **WHEN** the program executes `MDIForm1.Show` on the measured form with client dimensions 4560 by 3015 twips
- **THEN** `MDIForm_Resize` runs during the statement and reads scale dimensions 4500 by 2955
- **AND** `MDIForm_Activate` runs after the statement returns

#### Scenario: Show or load an MDI child

- **WHEN** a statement first shows an MDI child, or loads one with `AutoShowChildren` True, before its MDI parent has loaded
- **THEN** the interpreter SHALL run the child's Initialize, the parent's Initialize and hidden Load, then the child's Load
- **AND** the parent's Resize and the child's Resize run before the statement returns, with each Activate posted in that order
- **AND** both forms are visible and the parent precedes the child in `Forms`

#### Scenario: Start at an MDI child

- **WHEN** an MDI child is the startup object of a desktop or made program with an MDI parent
- **THEN** the interpreter SHALL run the same events as an explicit child `Show`, including when `AutoShowChildren` is False and the project has no standard module
- **AND** the program stays running until no forms remain loaded

#### Scenario: Load a child with AutoShowChildren False

- **WHEN** the program loads a child while `AutoShowChildren` is False
- **THEN** the child SHALL take its cascade position and load hidden
- **AND** showing the parent leaves the child hidden until its own `Show` or `Visible = True`
- **AND** unloading the parent also unloads any hidden children

#### Scenario: Show a child under a hidden parent

- **WHEN** a child becomes visible and its loaded parent is hidden
- **THEN** the runtime SHALL show the parent before showing the child
- **AND** a parent already shown since load receives no further Resize or Activate from this transition
- **AND** when the parent's own Load shows or loads the child, the parent's Resize runs there and every Activate waits
  until that Load returns, with no second parent Resize when the parent is shown after it

#### Scenario: Cascade children in a 4500 by 2955 twip workspace

- **WHEN** two ordinary MDI children are shown and one is unloaded and shown again
- **THEN** the child frames SHALL open at (0, 0), (390, 390) and (780, 780), each 3720 by 2175 twips with 3480 by 1590 twips of client area
- **AND** the coordinates are relative to the MDI workspace and use the runtime's 15 twips per device-independent pixel

#### Scenario: Change the active MDI child

- **WHEN** a statement shows another child or calls SetFocus on a different visible child
- **THEN** the interpreter SHALL post the old child's Deactivate and the new child's Activate in that order
- **AND** the parent's ActiveForm identifies the active child

#### Scenario: Hide an MDI child and show it again

- **WHEN** a program hides a child using `Hide` or `Visible = False`
- **THEN** the child SHALL read Visible False and retain its position and WindowState
- **AND** hiding an inactive child SHALL leave activation alone
- **AND** hiding the active child SHALL make the most recently active visible, unminimized child active, posting the old child's LostFocus if the form had focus, its Deactivate, then the new child's Activate and GotFocus if the form takes focus
- **AND** `Show` or `Visible = True` on the hidden child SHALL raise Resize during the statement and post Activate if it is unminimized and has no pending Deactivate of its own
- **AND** showing a minimized child SHALL leave activation alone
- **AND** `SetFocus` on a hidden child SHALL raise run-time error 5 at the statement

#### Scenario: Hide the last visible MDI child

- **WHEN** a program hides the active child and no other child is shown
- **THEN** ActiveForm SHALL read Nothing and the child SHALL receive LostFocus if the form had focus
- **AND** its Deactivate SHALL wait until another child is activated and run before that child's Activate
- **AND** showing the same child again first SHALL raise Resize during the statement, restore ActiveForm and discard the pending Deactivate without another Activate

#### Scenario: Refuse unmeasured MDI child visibility transitions

- **WHEN** a program attempts Hide or Visible False during the child's own Load, Resize, Activate or Deactivate, or Visible True in those events would re-show a child hidden since its first Show
- **OR** it hides the last visible, unminimized child while another is shown minimized, or unloads a child while the Deactivate of a child that handles it is pending
- **THEN** the runtime SHALL refuse with [#7744](https://github.com/hexide-io/HexIDE/issues/7744)

#### Scenario: Minimize and restore a child

- **WHEN** a statement minimizes the active child or restores a minimized child
- **THEN** the interpreter SHALL run the child's Resize during the assignment and post the change in child activation
- **AND** a minimized child remains visible with a 2400 by 420 twip frame at the bottom left and a zero-sized client
- **AND** restoration returns the child to its former size and position

#### Scenario: Unload an MDI form with two children

- **WHEN** a statement unloads the parent
- **THEN** the interpreter SHALL run the parent's QueryUnload with mode 1, both children's QueryUnload with mode 4, both children's Unload, then the parent's Unload
- **AND** both passes over the children follow `Forms` order

#### Scenario: Close an inactive child from its caption

- **WHEN** the user closes an inactive child with its close button
- **THEN** the runtime SHALL run that child's QueryUnload with mode 0, then its Unload
- **AND** the current child stays active

#### Scenario: Tab in an MDI child

- **WHEN** somebody presses Tab in the last control of an MDI child, or Shift+Tab in its first
- **THEN** the focus SHALL go to the first control of the same child, or its last, and to no other child ([measured](../../../docs/vb6-fidelity-oracle/an-mdi-form-and-its-child-at-run-time.md#tab-in-a-child-2026-12-28-9142-make-native-sp6), #9142)

The measured child lifecycle, activation and frame values come from the [SP6 oracle](../../../docs/vb6-fidelity-oracle/an-mdi-form-and-its-child-at-run-time.md)
and [oracle PR #7076](https://github.com/hexide-io/HexIDE/pull/7076). Hide, Show and Visible ordering also comes from
[oracle PR #7716](https://github.com/hexide-io/HexIDE/pull/7716) and the SP6 oracle's qi steps 4 and 5.
The fitted cascade wraps and applies to other saved
`Client` values by design. Pointer activation and the minimize and restore buttons use the same transitions as the
corresponding statements. A child with a saved `StartUpPosition`, `Left` or `Top` line SHALL refuse with #5313 before
Initialize. Maximizing or showing a child modally, calling `Arrange`, and a child's cancellation of a parent unload
SHALL refuse with #5313.

#### Scenario: Set the bounds of an MDI child

- **WHEN** a program assigns an MDI child's `Left`, `Top`, `Width` or `Height`, or calls `Move`
- **THEN** the bounds SHALL use whole twips relative to the workspace, with a minimum outer size of 2040 by 585 twips for a sizable child, 630 by 585 for a sizable tool window and none for the other border styles
- **AND** the outer bounds SHALL read back in twips, with `ScaleWidth` and `ScaleHeight` derived from the whole-pixel extent less the frame
- **AND** a size that changes in whole pixels SHALL raise one child Resize within the statement, including while hidden or in Load, while a smaller change or a position change alone raises none
- **AND** a shown child outside the workspace by a whole pixel, counted from half of one, SHALL update its scroll bars without raising the parent's Resize or changing activation or stacking
- **AND** a minimized child SHALL retain its normal bounds and raise error 384 after `Move` checks argument types or a property assignment converts its value
- **AND** `Move` SHALL validate all arguments before applying any bounds and follow the ordinary form's named-argument rules

#### Scenario: Open an MDI child of each BorderStyle

- **WHEN** an MDI child is shown with a fixed border, or with none
- **THEN** it SHALL open at its saved client size with a frame of 90 by 435 twips, or of nothing, where a sizable child opens at the size the workspace gives it with a frame of 240 by 585 twips

The bounds, event order and errors come from the [SP6 oracle](../../../docs/vb6-fidelity-oracle/an-mdi-form-and-its-child-at-run-time.md#a-childs-place-size-and-state-2026-12-22-make-native-and-p-code-sp6) and [#7839](https://github.com/hexide-io/HexIDE/issues/7839).

#### Scenario: Use a member a plain Form has and an MDI form lacks

- **WHEN** the program probes a Form-only member with `CallByName` on an MDI form, or makes one of the measured direct accesses through an `Object` holding that form
- **THEN** the member access raises run-time error 438
- **AND** the measured early-bound accesses report the compile error "Method or data member not found" when the statement executes

#### Scenario: Execute Line, Circle or PSet on an MDI form

- **WHEN** code executes a bare or qualified early-bound `Line`, `Circle` or `PSet` on an MDI form
- **THEN** the interpreter SHALL report the compile error "Method or data member not found" before drawing, as measured in [#6734](https://github.com/hexide-io/HexIDE/issues/6734)

#### Scenario: Execute Scale or Set Font on an MDI form

- **WHEN** code executes a qualified `Scale` statement or member `Set … .Font = …` through an Object or Variant holding an MDI form
- **THEN** the interpreter SHALL raise run-time error 438, following the [CallByName measurements](../../../docs/vb6-fidelity-oracle/which-of-a-forms-members-an-mdi-form-has.md#late-bound-project-l)
- **AND** the interpreter SHALL report the compile error "Method or data member not found" when an early-bound statement executes, including bare `Scale` in the MDI form's module, as [#6734 measured](../../../docs/vb6-fidelity-oracle/which-of-a-forms-members-an-mdi-form-has.md#early-bound-scale-set-font-drawing-and-scaleheight-on-an-mdi-form-2026-12-12-6734-make-native-and-p-code-sp6)
- **AND** the scale and font SHALL retain their previous values

#### Scenario: Assign an MDI form's ScaleWidth

- **WHEN** the program assigns `ScaleWidth` through an `Object` holding the MDI form, directly or with `CallByName` and `VbLet`
- **THEN** the assignment raises run-time error 383 and preserves the previous value
- **AND** an early-bound assignment reports the restricted-function compile error when the statement executes

#### Scenario: Assign an MDI form's ScaleHeight

- **WHEN** the program assigns `ScaleHeight` through an `Object` or `Variant` holding the MDI form, or uses `CallByName` with `VbLet`
- **THEN** the assignment SHALL raise run-time error 383 and preserve the previous value
- **AND** an early-bound assignment SHALL report the restricted-function compile error when the statement executes, as measured in [#6734](https://github.com/hexide-io/HexIDE/issues/6734)

### Requirement: The MDI menu bar shows the active child's menus

An active MDI child with saved menus SHALL supply the MDI form's in-window menu bar. A child whose menus are
all hidden SHALL leave the bar empty. A child without menus, or the absence of an active child, SHALL leave
the MDI form's own menus on the bar. Clicks and shortcuts SHALL run in the module that owns the displayed
menus. Child frames SHALL have no menu bar of their own.
[VB6 SP6 menu measurements](../../../docs/vb6-fidelity-oracle/menus-at-run-time-and-the-menu-bar.md#an-mdi-childs-menu-bar-2026-11-21-4946-sp6).

#### Scenario: Hide or show the active child's only top-level menu

- **WHEN** a program changes the menu's `Visible` while the child is active
- **THEN** the bar's items SHALL change immediately
- **AND** at the next message the bar's appearance or disappearance SHALL change the MDI form's `ScaleHeight` by 300 twips, with one MDI form Resize
- **AND** hiding the last visible item under a menu SHALL still raise 387

#### Scenario: Change the MDI form's own menus while the child's menus are on the bar

- **WHEN** a program changes the `Visible` of the MDI form's own top-level menus
- **THEN** the displayed items and client area SHALL stay as they were, with no MDI form Resize

Child `WindowList`, saved `NegotiateMenus`, a maximized child's bar and child menus on the system menu bar
path SHALL refuse with #5313.

### Requirement: An MDI menu bar and aligned PictureBoxes share the client area

The MDI form SHALL use its saved client size for the menu bar, controls and workspace. A visible menu bar occupies
the top of the client area and uses the same white brush as an ordinary form, inferred in [#7154](https://github.com/hexide-io/HexIDE/issues/7154).
The runtime SHALL support PictureBoxes on the top, bottom, left and right edges, Toolbars on the top or bottom edge
and a StatusBar on the bottom edge. The top edge can stack PictureBoxes and Toolbars, and the bottom edge
can stack PictureBoxes and one StatusBar. The form also supports Timer, CommonDialog and ImageList.
[VB6 SP6 client-area measurements](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md).

#### Scenario: An aligned PictureBox contains intrinsic controls

- **WHEN** an MDI form without a right-aligned PictureBox loads an aligned PictureBox that contains unaligned intrinsic controls, including controls nested in a Frame or another PictureBox
- **THEN** the runtime SHALL place each control relative to its own container, return that container from `Container`, and list each control once in the MDI form's `Controls`
- **AND** the MDI form SHALL focus its first tab stop after Activate when shown

#### Scenario: Hide the aligned PictureBox while its TextBox has focus

- **WHEN** the program sets that PictureBox's Visible to False
- **THEN** the workspace SHALL reclaim the box's height, and focus and the active child SHALL stay where they were without raising events
- **AND** a Label inside the box SHALL continue to read its own Visible

#### Scenario: Focus moves between an aligned PictureBox's controls and the active child

- **WHEN** `SetFocus` moves focus between the MDI form's own control and the active child
- **THEN** the old control's LostFocus and the new control's GotFocus SHALL run after the statement, with no form activation events
- **AND** `Screen.ActiveForm` and `Screen.ActiveControl` SHALL follow focus and the MDI form's `ActiveForm` SHALL keep naming the child
- **AND** each form's `ActiveControl` SHALL retain its own last focused control

These rows were measured in VB6 SP6 in [oracle PR #7241](https://github.com/hexide-io/HexIDE/pull/7241).

#### Scenario: Assign Value to the controls on the MDI form's aligned PictureBox

- **WHEN** the program sets a CommandButton's Value to True, checks an unchecked CheckBox with Value = 1, or selects a previously unselected OptionButton with Value = True
- **THEN** the control SHALL raise Click during the assignment without taking focus, as measured in [oracle PR #7241](https://github.com/hexide-io/HexIDE/pull/7241)

#### Scenario: Load a carried control saved without alignment directly on the MDI form

- **WHEN** an MDI form without a right-aligned PictureBox has a carried, unmodelled control directly on the form whose saved `Align` is absent or `0`
- **THEN** the runtime SHALL use the ordinary-form control loader for that block, including its control-specific refusal before Initialize if the loader cannot create it

VB6 allows a control directly on an MDI form if it aligns or is invisible at run time ([#7500](https://github.com/hexide-io/HexIDE/issues/7500)).

#### Scenario: An aligned PictureBox contains a modelled common control

- **WHEN** an MDI form without a right-aligned PictureBox loads an aligned PictureBox containing an unaligned modelled control such as an MSComctlLib ProgressBar or ListView
- **THEN** the runtime SHALL use ordinary-form hosting, keep the saved Left and Top relative to the PictureBox, and return the PictureBox from `Container`
- **AND** clicking the control SHALL run its Click handler on the MDI form

This extends the intrinsic-control measurements by inference in [#7494](https://github.com/hexide-io/HexIDE/issues/7494).

#### Scenario: An aligned PictureBox contains a carried control

- **WHEN** an MDI form without a right-aligned PictureBox loads a carried block saved inside an aligned PictureBox or a container within it
- **THEN** the runtime SHALL use ordinary-form hosting, keeping the saved position relative to the immediate container and returning that container from `Container`
- **AND** if it cannot create or host the carried control, it SHALL refuse before Initialize and name the saved container

This extends project ra's [intrinsic-control containment measurements](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#ra-focus-between-the-mdi-forms-controls-and-its-child) by inference in [#7528](https://github.com/hexide-io/HexIDE/issues/7528).

#### Scenario: Refuse an unmeasured MDI configuration

- **WHEN** the saved MDI form uses an unsupported top-level control shape or alignment, a project UserControl or modelled control with nonzero Align inside a PictureBox, a Toolbar holding a Label, Image, Line or Shape, a bottom Toolbar holding controls, a Toolbar array element holding controls, an empty Toolbar with a Style other than 0 or 1, a shared left or right edge, a right PictureBox with a saved Index or an aligned control on the left edge, a StatusBar sharing the top edge, a Toolbar sharing the bottom edge with a control outside its array, multiple StatusBars on the bottom, tied saved positions on a shared edge, or a bar hidden at load
- **THEN** the runtime SHALL refuse before Initialize and name the unsupported configuration and #5313

#### Scenario: Refuse an unmeasured empty flat Toolbar on an MDI form

- **WHEN** an empty Toolbar on the saved MDI form has Style 1 and its saved ButtonHeight is omitted or has a value other than 582 or 1005 HIMETRIC
- **THEN** the runtime SHALL refuse before Initialize and name [#7824](https://github.com/hexide-io/HexIDE/issues/7824)

#### Scenario: Show the measured MDI form with its menu and aligned controls

- **WHEN** the program shows the 4560 by 3015 twip client with a File menu, 600-twip top, 300-twip bottom and 900-twip left PictureBox
- **THEN** the MDI form SHALL read 4800 by 3600 twips outside and 3600 by 1755 twips of workspace
- **AND** the top and bottom controls span the client width and the left control fills the height between them
- **AND** the MDI form's Resize runs first, then each aligned control's Resize in top, bottom, left order, as measured in
  [#7168](https://github.com/hexide-io/HexIDE/issues/7168) and the
  [VB6 SP6 Resize order probe](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#the-resize-order-scrollbars-false-a-toolbar-and-a-statusbar-2026-12-15-5313-7168)
- **AND** the first two child frames cascade at (0, 0) and (390, 390), each 3210 by 1365 twips

#### Scenario: Resize the MDI form's client area

- **WHEN** the program resizes the client area of a loaded MDI form with no right-aligned PictureBox, or the window system resizes it after its first Show
- **THEN** the MDI form's Resize SHALL run first, then each aligned PictureBox whose dimensions changed SHALL raise Resize in top, bottom, left order and from the outside in along each edge

#### Scenario: Lay out a right-aligned PictureBox

- **WHEN** the program shows an MDI form with one empty right-aligned PictureBox, alone or with one empty top and bottom PictureBox in right–bottom–top or top–bottom–right saved order
- **THEN** the box SHALL keep its width, track the right edge and span the height left by the horizontal controls
- **AND** the workspace SHALL exclude its width

[#7495](https://github.com/hexide-io/HexIDE/issues/7495), [VB6 SP6 ta and tb, oracle PR #7659](https://github.com/hexide-io/HexIDE/pull/7659).

#### Scenario: Stack controls on the top and bottom edges

- **WHEN** the MDI form loads with a supported shared edge
- **THEN** controls SHALL stack from the outside in, by ascending saved Top on the top edge and descending saved Top + Height on the bottom edge
- **AND** any hidden PictureBox SHALL take no space and keep its place in the stack
- **AND** Show SHALL raise Resize for each PictureBox in stack order, including hidden boxes, whose places in the event order are inferred
- **AND** hiding a control SHALL close up the stack, raise no MDI Resize and raise Resize only for PictureBoxes whose size changes

[VB6 SP6 shared-edge measurements](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#rc-rc2-and-rd-several-controls-on-one-edge).

#### Scenario: Resize the aligned controls and workspace

- **WHEN** an MDI form without a right PictureBox assigns Height to a PictureBox alone on the top edge and only that box and a left PictureBox that precedes it in the saved form change size
- **THEN** the runtime SHALL raise Resize on the side PictureBox first and the top PictureBox second
- **AND** a Height assignment to a PictureBox on a shared edge SHALL succeed when no other PictureBox changes size, with Resize only if the assigned box changes size
- **AND** other PictureBox Width and Height assignments SHALL refuse naming #5313
- **AND** changing a PictureBox's visibility raises Resize only on PictureBoxes whose size changes, refusing if several would resize

#### Scenario: Refuse an unmeasured saved layout with a right-aligned PictureBox

- **WHEN** the saved layout includes a right PictureBox with different aligned neighbours or order, a control inside any aligned box, a hidden aligned box, a saved Index, AutoSize enabled on an aligned box, or any other control directly on the form besides menus, Timer, CommonDialog and ImageList
- **THEN** the runtime SHALL refuse before Initialize and name the unsupported configuration and #5313

#### Scenario: Refuse layout changes with a right-aligned PictureBox present

- **WHEN** a program changes the size, visibility, alignment, place, stacking order or container of an aligned control, adds a control at run time, changes the menu bar's row count, or assigns the form's Width, Height or WindowState or sizes it with Move
- **THEN** the runtime SHALL refuse and name the operation and #5313 without changing the aligned layout

#### Scenario: Put back an MDI form with a right-aligned PictureBox that a person resizes

- **WHEN** a person drags, snaps or maximizes the form after its first Show
- **THEN** the form SHALL return to the size it had, raise no Resize, and leave the program running
- **AND** the Immediate window SHALL say why once in a run
- **AND** minimizing and restoring the form, or moving it to a screen with another scaling, SHALL raise no Resize and say nothing

The resizes VB6 was measured on are [#7725](https://github.com/hexide-io/HexIDE/issues/7725).

#### Scenario: Refuse a re-show or direct positioning on a shared edge

- **WHEN** the program sets Visible to True on a hidden control on a shared edge, assigns Top or Left to a PictureBox on a shared edge, or calls its Move method
- **THEN** the runtime SHALL refuse at the statement and name the operation and #5313 without changing the layout
- **AND** setting Visible to True on an already visible control SHALL leave the layout alone, by inference

[VB6 SP6 re-show measurements](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#toolbars-and-statusbars-on-every-edge-their-geometry-at-run-time-and-a-re-show-that-no-reading-fits-2026-12-17-5313-7210-7168-make-native-and-p-code-sp6).

#### Scenario: Lay out aligned Toolbars and StatusBars

- **WHEN** a running MDI form has a top- or bottom-aligned Toolbar or a horizontal StatusBar, alone when top-aligned
- **THEN** the runtime SHALL span the client below the menu with each bar and subtract its height from the workspace
- **AND** a StatusBar keeps its own height and a Toolbar with buttons uses the existing contents-based height
- **AND** on load, an empty Toolbar saved with Style 0 SHALL use the larger of its saved Height and its saved HIMETRIC ButtonHeight rounded to whole pixels plus six pixels, as measured by [oracle PR #7197](https://github.com/hexide-io/HexIDE/pull/7197)
- **AND** on load, an empty Toolbar saved with Style 1 SHALL be 570 twips high for a saved ButtonHeight of 582 HIMETRIC and 600 twips for 1005 HIMETRIC, as measured in [#7233](https://github.com/hexide-io/HexIDE/issues/7233)
- **AND** hidden horizontal bars track the client width through form resizes

#### Scenario: Lay out a side StatusBar

- **WHEN** the saved MDI form has a StatusBar alone on its left or right edge
- **THEN** the StatusBar SHALL keep its saved width, span the remaining client height and track that edge through form resizes
- **AND** the workspace SHALL exclude the StatusBar's width

#### Scenario: Load a StatusBar with no saved Align

- **WHEN** a StatusBar is saved without an Align line
- **THEN** it SHALL be treated as top-aligned and Align SHALL read 1

[#7495](https://github.com/hexide-io/HexIDE/issues/7495), [VB6 SP6 st1, st3, st4 and st0](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#toolbars-and-statusbars-on-every-edge-their-geometry-at-run-time-and-a-re-show-that-no-reading-fits-2026-12-17-5313-7210-7168-make-native-and-p-code-sp6).

#### Scenario: Assign Style on an empty Toolbar

- **WHEN** the program assigns Style 0 or 1 to an aligned Toolbar that has never had buttons on an ordinary or MDI form
- **THEN** its drawn and reported height SHALL use its saved button height rounded to whole pixels plus two pixels for Style 1 or six for Style 0, for the measured shapes in [#7233](https://github.com/hexide-io/HexIDE/issues/7233)
- **AND** an MDI form SHALL update its workspace without raising Resize, while an ordinary form keeps its ScaleHeight
- **AND** repeating the current Style SHALL use the same rule by inference

#### Scenario: Hide and show an aligned Toolbar or StatusBar

- **WHEN** the program hides an aligned bar or shows an aligned bar alone on its edge
- **THEN** the runtime SHALL update the workspace, keep the hidden bar at its last position and return a shown bar to its edge
- **AND** child windows keep their bounds and only PictureBoxes whose dimensions changed raise Resize, as measured in the [VB6 SP6 visibility probe](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#a-toolbar-or-statusbar-alone-on-its-edge-and-each-shown-again-beside-a-picturebox-2026-12-15-5313-7168)

#### Scenario: Show an MDI form with controls held by its Toolbar

- **WHEN** the program shows the measured MDI form with a top-aligned MSComctlLib Toolbar holding a ComboBox
- **THEN** the ComboBox's Container SHALL be the Toolbar and its Left and Top SHALL be 60 and 30 twips relative to the Toolbar
- **AND** the Toolbar SHALL be 420 twips high and the MDI workspace SHALL be 4500 by 2535 twips
- **AND** widening the form by 1500 twips SHALL leave the ComboBox at 60, 30, as measured in [VB6 SP6 se1](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#toolbars-and-statusbars-on-every-edge-their-geometry-at-run-time-and-a-re-show-that-no-reading-fits-2026-12-17-5313-7210-7168-make-native-and-p-code-sp6)

#### Scenario: Refuse unmeasured geometry changes on aligned bars

- **WHEN** the program assigns Width, Left or Top, calls Move on either bar, or assigns Align or Height on a StatusBar
- **THEN** the runtime SHALL refuse at the statement and name the member and #5313

#### Scenario: Widen the parent while the workspace overflows

- **WHEN** the program widens the measured MDI form with scroll bars enabled from 4800 to 6300 twips after enlarging the top and hiding the bottom PictureBox
- **THEN** the MDI form's Resize SHALL read ScaleWidth 4845 and ScaleHeight 1200, before the top and hidden bottom controls raise Resize
- **AND** after DoEvents the MDI form reads ScaleHeight 1455 with no further Resize
- **AND** the runtime exposes scroll bars for overflowing children, inferred from the measured 255-twip loss per axis

#### Scenario: Run an MDI form saved with ScrollBars False

- **WHEN** an MDI form is saved with `ScrollBars = False` and a child overflows its workspace
- **THEN** the runtime SHALL keep both scroll bars disabled and report the entire workspace as `ScaleWidth` and `ScaleHeight`
- **AND** the layout and Resize order on Show and when the parent is widened follow the
  [VB6 SP6 ScrollBars False measurements](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#the-resize-order-scrollbars-false-a-toolbar-and-a-statusbar-2026-12-15-5313-7168)

### Requirement: A lone aligned StatusBar follows an ordinary form's client

The runtime SHALL place the only StatusBar on an ordinary form at load if it is a direct child saved with
`Align` 1 or 2, belongs to no control array, and no other saved control has nonzero alignment. A bottom
StatusBar may have Toolbars on the top edge. The bar SHALL span the client, below any menu bar, and take
its top or bottom position from that client. The measurements come from [VB6 SP6, #7861](https://github.com/hexide-io/HexIDE/issues/7861).

#### Scenario: Resize the form with a visible StatusBar

- **WHEN** the form changes size, including in `Form_Load`, by a window-edge drag, or on maximize or restore, or when
  a posted menu-bar change changes the client height, as exercised in the round-two review of #7861
- **THEN** `Form_Resize` SHALL read the new client size and the previous bar bounds
- **AND** the bar SHALL take its new bounds after `Form_Resize` returns, with spring panel widths available on the next statement

#### Scenario: Hide the StatusBar, resize the form, then show the bar

- **WHEN** the bar's own `Visible` is false and the client changes size
- **THEN** the bar SHALL take the new client width and keep its `Top` until it is shown
- **AND** showing the bar SHALL place it at its edge immediately, without raising `Form_Resize`

#### Scenario: Assign the StatusBar's alignment or dimensions

- **WHEN** the program assigns `Height` or switches to a supported `Align` of 1 or 2
- **THEN** the bar SHALL meet the selected edge at its new height while visible, without raising `Form_Resize`
- **AND** while aligned, assigning `Width` SHALL raise 387 and assigning `Top` SHALL leave the bar in place
- **AND** assigning `Align` 0 SHALL leave the bar in place and stop subsequent layout until it is aligned again
- **AND** an assignment to `Height` or a supported `Align` during `Form_Resize` SHALL defer edge layout until the handler returns

#### Scenario: Preserve existing setters for unmeasured placements

- **WHEN** code assigns `Left` or calls `Move` on the StatusBar during `Form_Resize`
- **THEN** the runtime SHALL keep the placement assigned by that handler
- **AND** a bottom bar switched to `Align` 1 SHALL leave this layout if there is a top-aligned Toolbar or a Toolbar
  saved with buttons at any alignment

### Requirement: Saved aligned Toolbar arrays run on ordinary and MDI forms

The runtime SHALL load saved MSComctlLib Toolbar array elements with no held controls and Align 1 or 2.
Elements SHALL stack outside in by saved position. Each element SHALL be accessible by its Index and count
as one control in the form's Controls collection. [#7310](https://github.com/hexide-io/HexIDE/issues/7310).

#### Scenario: Show and hide elements of an aligned Toolbar array

- **WHEN** an ordinary or MDI form shows an aligned Toolbar array and the program hides one element
- **THEN** the visible elements SHALL close up along their edge
- **AND** on an ordinary form the bars SHALL follow its client width and reflow when a bar changes height, while the form's ScaleHeight stays the same
- **AND** on an MDI form the workspace SHALL reclaim the space the hidden element occupied

[VB6 SP6 ta1](../../../docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md#controls-held-by-a-bar-and-a-bar-control-array-on-an-ordinary-form-2026-12-17-7309-7310-make-native-and-p-code-sp6),
[VB6 SP6 se2](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#toolbars-and-statusbars-on-every-edge-their-geometry-at-run-time-and-a-re-show-that-no-reading-fits-2026-12-17-5313-7210-7168-make-native-and-p-code-sp6).

#### Scenario: Deliver a Toolbar array element's item event

- **WHEN** an element raises ButtonClick, ButtonDropDown or ButtonMenuClick
- **THEN** the form handler SHALL receive the element's Index before the button or menu item, following the control-array event convention by inference

#### Scenario: Refuse an unsettled saved Toolbar array layout

- **WHEN** array elements on the same edge have tied saved positions, or an ordinary form has an aligned PictureBox or a control outside the array on the array's edge
- **THEN** the runtime SHALL refuse before Initialize and name the unsupported configuration

#### Scenario: Refuse an MDI Toolbar array re-show on a shared edge

- **WHEN** the program re-shows a hidden element that shares its edge with a visible bar on an MDI form
- **THEN** the runtime SHALL refuse at the assignment and name the shape

### Requirement: Load SHALL add an element to a Toolbar array on an ordinary form

On an ordinary form's top or bottom edge, each newly loaded Toolbar array element SHALL go outside the elements already on
that edge ([#7400](https://github.com/hexide-io/HexIDE/issues/7400)). Separate Toolbars on one edge aren't stacked yet
([#7402](https://github.com/hexide-io/HexIDE/issues/7402)).

#### Scenario: Hide and re-show an element of the stack

- **WHEN** the program hides or re-shows an element
- **THEN** the stack SHALL keep its order, with only visible elements taking space
- **AND** the form's ScaleHeight SHALL stay the same
- **AND** an all-visible bottom stack SHALL start at its saved Top positions and reflow as measured on visibility changes and client-height changes
- **AND** a bottom stack with an element saved hidden SHALL close up at load

#### Scenario: An element wraps its buttons

- **WHEN** an element draws more than one row of buttons
- **THEN** the elements SHALL stack using their drawing heights and refuse to re-show an element beside a visible one, until [#7817](https://github.com/hexide-io/HexIDE/issues/7817) applies VB6's rule

#### Scenario: Two elements of an edge were hidden at once

- **WHEN** the program has had two elements of one edge hidden at the same time, both shown before
- **THEN** re-showing an element beside a visible one on that edge SHALL refuse, since VB6 can change the order there ([#7402](https://github.com/hexide-io/HexIDE/issues/7402))

#### Scenario: Load and unload an aligned Toolbar array element

- **WHEN** the program uses Load to add an element to a supported ordinary-form Toolbar array
- **THEN** the new element SHALL start hidden with the template's size and saved buttons, at the end of the Controls collection
- **AND** every other control's TabIndex SHALL be what it is without the Toolbar, until [#7880](https://github.com/hexide-io/HexIDE/issues/7880) gives a Toolbar its place in the tab order
- **AND** Unload SHALL remove a loaded element and close the stack, or raise 362 if the element is saved in the .frm
- **AND** unloading a loaded element SHALL release its ImageList bindings and declaring form event registration, including when its Click handler unloads it

[VB6 SP6 Toolbar array Load](../../../docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md#load-of-new-elements-into-a-toolbar-array-on-an-ordinary-form-2026-12-22-7400-make-native-and-p-code-sp6).

#### Scenario: Refuse to load a Toolbar element in an unmeasured configuration

- **WHEN** the program uses Load to add an element to a Toolbar array outside an ordinary form or a supported top or bottom stack
- **OR** the lowest saved element holds controls, has wrapped buttons or names an ImageList, HotImageList or DisabledImageList
- **OR** the program has changed that element's properties, size or buttons, or moved a bar on its edge
- **OR** a button of the template has a saved or assigned image, or its saved ImageList name did not resolve
- **THEN** the runtime SHALL refuse before creating an element or moving any bars, citing #8371

### Requirement: A saved MDI WindowList menu lists shown children

A top-level menu on an MDI form saved with `WindowList = True` SHALL list children in the order they were first
shown, up to nine, numbered by caption. The active child's entry SHALL be checked. An unloaded child leaves the
list. The menu SHALL show a separator before the list if its own items include a visible item.
[VB6 SP6 WindowList measurements](../../../docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#re2-and-rf2-the-windowlist-menu).

#### Scenario: Hide and show a listed child

- **WHEN** a listed child hides
- **THEN** its entry SHALL leave the list and the newly active child's entry SHALL be checked, if one is active
- **AND** when the hidden child is shown again, it SHALL join at the end of the list

#### Scenario: More than nine children are shown

- **WHEN** the active child is past ninth in the list
- **THEN** it SHALL exchange places with the ninth child and keep their relative order when other children leave the list
- **AND** the menu SHALL append `&More Windows...` while more than nine children are shown
- **AND** choosing that entry leaves the workspace as it is

#### Scenario: Use the WindowList menu

- **WHEN** the WindowList menu opens, or is clicked while it has no items
- **THEN** it SHALL raise the menu's Click once
- **AND** choosing a child entry SHALL request activation through the same path as SetFocus, as specified by [#7254](https://github.com/hexide-io/HexIDE/issues/7254)

#### Scenario: Refuse other WindowList configurations

- **WHEN** a saved MDI form has a nested or a second WindowList menu
- **THEN** the runtime SHALL refuse before Initialize and name the unsupported configuration and #5313
- **AND** reading or assigning WindowList on an MDI menu SHALL still refuse at the statement
