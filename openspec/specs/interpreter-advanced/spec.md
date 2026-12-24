# interpreter-advanced Specification

## Purpose
Define the interpreter's object model — multiple modules, user-defined types, classes, properties and events —
and, more importantly, define where it stops and why stopping there is deliberate.

These constructs are what separates a program from a script. A large share of real VB6 is built on a
collection of objects with properties and events, so an engine without them can run examples but not
anything a developer recognises as their own code.

This capability carries the scope statement for the whole interpreter. The interpreter is an engine that runs
VB6 programs, a peer behind the same seams as any other engine rather than a fallback, and a construct VB6 runs
that it refuses is a gap to fill. What it does not build is a language engine's work: binding and static
analysis. That limit is a requirement here in the same way the behaviour is, and it is expected to hold after
the project is public and taking contributions, which is precisely when it will be tested. Behavioural fidelity within the implemented surface, and the rule that uncertain
semantics are verified against the original product rather than guessed, are specified in `interpreter-core`
and apply here unchanged.

## Requirements

### Requirement: Arrays declared As New create each element lazily
The interpreter SHALL keep each element of a class or Collection array declared `As New` as Nothing until an
expression reads it, and then make it. Set to Nothing SHALL release an element without making one, and Erase of
a fixed array SHALL release every made element. For Each SHALL see untouched elements as
Nothing and make none. A non-Static local array SHALL release its elements on return. The measured rules are in
the [As New oracle](../../../docs/vb6-fidelity-oracle/as-new.md).

#### Scenario: Each use makes only the element it reads
- **WHEN** `Dim a(3) As New Class1` is declared and `a(1).X = 5` executes
- **THEN** only a(1) has been made
- **AND** `a(2) Is Nothing` makes a(2) and reads False
- **AND** after `Set a(1) = Nothing`, its next use makes a fresh instance with X back at zero

#### Scenario: Enumeration observes storage without creating objects
- **WHEN** For Each with a Variant variable enumerates an As New array containing untouched elements
- **THEN** it visits every element and sees each untouched element as Nothing
- **AND** it makes no instances

### Requirement: Chained named-member writes preserve their owner's semantics
The interpreter SHALL resolve module-qualified UDT field writes against the module-owned record,
including an indexed record, and SHALL resolve a chained `Set` prefix before storing the final reference.
A field write through a UDT-returning property or function SHALL modify only the returned copy,
evaluate the member once and never invoke a corresponding `Property Let`.

#### Scenario: Qualified record store
- **WHEN** `Module1.p.In1.Z = 42` executes against the module's nested UDT variable
- **THEN** `p.In1.Z` reads 42

#### Scenario: Chained object reference store
- **WHEN** `Set Module1.o.H.Child = l` executes through class-instance fields
- **THEN** `o.H.Child Is l` is True

#### Scenario: Store into a returned record
- **WHEN** `b.U.Z = 5` executes with `b.U` returning a copy of a record whose Z is 3
- **THEN** the backing record's Z stays 3, the getter runs once and its Let accessor never runs

Measurements: [#173](https://github.com/hexide-io/HexIDE/issues/173), vb6.exe SP6 native and p-code,
2026-11-14. Class-typed UDT fields also support these chained stores (#3924, measured B3/B4).

### Requirement: The interpreter SHALL run VB6 programs within the syntax-tree limit
The interpreter SHALL aim to run every valid VB6 program as VB6 runs it, and SHALL do so by executing the
concrete syntax tree: it SHALL NOT build a bound syntax tree or perform static semantic analysis.

#### Scenario: A change that runs more of VB6
- **WHEN** a change makes the engine run a construct VB6 runs, with the construct's behaviour measured on vb6.exe
- **THEN** it is in scope, whatever it adds to the engine's coverage

#### Scenario: A capability that belongs to a real engine
- **WHEN** a capability requires whole-program analysis, a compilation stage, or an execution model this
  engine does not have
- **THEN** it belongs behind the replaceable backend seam rather than here

Coverage is the goal, so a change that makes the engine run more of VB6 is in scope, provided the behaviour it
implements was measured on vb6.exe rather than guessed. The limit is binding: relating one symbol to another
without executing either, which is a language engine's work behind the replaceable backend seam. Collecting
symbols ahead of execution stays inside the limit, and relating them does not. The cost of the limit is
diagnostics, not constructs. An error VB6 finds before the program runs may surface here as the statement
executes, with VB6's error number, and an error on a path the program never takes may not surface at all.
What is never acceptable is a value VB6 would not produce: a construct the engine cannot run faithfully is
refused, not approximated.

### Requirement: Interpreter approximations SHALL preserve results
Within that limit it MAY approximate when and how an error surfaces, and it SHALL NOT approximate a result.

#### Scenario: An approximation that would change a value
- **WHEN** the only way to run a construct would produce a value VB6 does not
- **THEN** the engine refuses the construct instead

### Requirement: The interpreter SHALL target the classic Microsoft dialect family only
The interpreter SHALL implement the language as shipped by Microsoft — VB6, VBA and VBScript — and SHALL NOT
implement language extensions introduced by other implementations of the language beyond that family.

#### Scenario: A construct from another implementation's extended surface
- **WHEN** a program uses a language construct that no Microsoft-era release shipped
- **THEN** the engine stops before any statement runs with one compile error identifying the construct as outside VB6, VBA and VBScript
- **AND** the error names no other implementation and does not describe the construct as planned work

#### Scenario: Compound assignment is outside the classic dialects
- **WHEN** a program uses `+=`, `-=`, `*=`, `/=`, `\=`, `^=` or `&=`
- **THEN** the engine SHALL refuse it at load with the construct as typed and its line
- **AND** the message reads `<construct> isn't part of VB6, VBA or VBScript, so this interpreter doesn't run it.`

#### Scenario: An Optional parameter has a default in a procedure header
- **WHEN** a typed `Optional` parameter has an explicit default in a procedure header, including `Property Get`,
  `Property Let` and `Property Set`
- **THEN** the variable initialiser check SHALL allow the default through to parsing

The corpus report and interpreter reproduction are in [#6600](https://github.com/hexide-io/HexIDE/issues/6600).

#### Scenario: Describing what the interpreter supports
- **WHEN** the interpreter's language support is described
- **THEN** it claims only the classic dialect family, and lists no extended-surface feature as planned

This is a wall of principle, not of difficulty. Another implementation's extensions are that project's
reason to exist and the thing people pay for; implementing them would take something that is not ours to
take, from a project this one would rather see succeed and expects to depend on. The test is simply whether
a construct shipped in a Microsoft-era release. Presentation is part of the requirement: the extended
surface is not advertised as compatible, and no part of it appears as planned work.

### Requirement: Unimplemented constructs SHALL be documented as boundaries
Each construct the engine does not implement SHALL be recorded with what stops it: binding, which is a
permanent boundary; the tree-walk execution model; or a missing input, such as a type library.

#### Scenario: Meeting a documented boundary
- **WHEN** a program uses a construct on the boundary map
- **THEN** it fails clearly, and the boundary map already says so

#### Scenario: Bang access on a value that holds no items
- **WHEN** a name after `!` is looked up in a value that is neither a Collection, a form nor a form's Controls
- **THEN** the interpreter refuses it with a message naming the name after `!`
- **AND** the host reports the limitation without a trappable VB6 error number

#### Scenario: Recording a new boundary
- **WHEN** a construct is found to be out of reach
- **THEN** it is added to the boundary map with what it is, rather than minimised

The permanent part of that record is a deliverable: it tells a developer exactly when to reach for a real
engine, which is more useful than a partial implementation that fails somewhere they cannot predict. It also
makes the deferrals coherent — someone can read the whole edge at once instead of discovering it one crash
at a time.

### Requirement: An unmeasured construct SHALL be recorded as a gap
A construct stopped only because its behaviour is unmeasured SHALL be recorded as a gap to fill, not as a
boundary.

#### Scenario: A construct is blocked only by a missing measurement
- **WHEN** a construct is stopped only because its behaviour is unmeasured
- **THEN** it is recorded as a gap to fill, not as a boundary

### Requirement: Names SHALL resolve across modules at execution time
A program SHALL be able to span multiple standard and class modules, with names resolved against a runtime
registry as execution reaches them, and SHALL NOT depend on any resolution performed before execution.

#### Scenario: Calling across modules
- **WHEN** a procedure in one module calls a procedure declared in another
- **THEN** the call resolves at execution time and runs

#### Scenario: A name that does not resolve
- **WHEN** a name cannot be resolved
- **THEN** the failure is raised as a runtime error when that statement executes, not before the program runs

#### Scenario: A Type field or procedure result names a Type
- **WHEN** allocating a scalar or array field of a Type, or the result of a Function or Property Get
- **THEN** the interpreter SHALL resolve the name from the module that declares that Type or procedure
- **AND** an unqualified name takes the module's own Type or Enum first, then a unique visible Public Type
- **AND** a library's Enum, such as `VbMsgBoxResult` or `VBA.VbMsgBoxResult`, makes the field or result a Long
- **AND** an array result starts with no elements, an Enum's being a `Long()`
- **AND** a module qualifier selects the named module and checks visibility
- **AND** nested Types resolve their fields from their own declaring modules

#### Scenario: A ByRef parameter's type differs from its caller's variable's
- **WHEN** a `ByRef` parameter declared as a class or an interface of the project is given a variable, an array's element or a `Type`'s field declared as something else
- **THEN** its members SHALL be found through the parameter's own type, as a `ByVal` parameter's are
- **AND** the caller's variable SHALL read as it's declared, during the call and after it

#### Scenario: Code reads an Enum-qualified member
- **WHEN** a standard module, class or form reads a member through its Enum name in a procedure, Const or array bound
- **THEN** the interpreter SHALL use the Enum visible from that code's module
- **AND** another module's Private Enum cannot supply the member or hide an in-box Enum
- **AND** qualifying the Enum with another module's name still requires that Enum to be Public

#### Scenario: An Enum names a member of an earlier Enum built on a Const
- **WHEN** a member's value names, bare or by its Enum, a member of an Enum above it in the module whose own value names a `Const`
- **THEN** it SHALL have the value VB6 gives it, as measured in [#8398](https://github.com/hexide-io/HexIDE/issues/8398)
- **AND** a member that names a later one, and a circle within the module, SHALL be refused with "Constant expression required"

The field, result and Enum cases are measured in [#8021](https://github.com/hexide-io/HexIDE/issues/8021).

Resolving at execution is what an interpreter does, and it keeps this side of the boundary: a registry
consulted as a call happens is execution machinery, whereas the same information computed ahead of time in
order to check a program would be the bound model this engine deliberately does not build. The visible
consequence is that a name or type error appears when the statement runs, with VB6's error, rather than
before the program starts.

### Requirement: User-defined types SHALL have value semantics
A user-defined type SHALL be copied on assignment and when passed by value, so that modifying one copy does
not affect the other.

VB6 user-defined types are values, and code relies on it — assigning a record to take a working copy is
ordinary practice. An implementation that shared a reference instead would run such a program and silently
corrupt the original, which is the failure mode hardest to attribute to the engine rather than to one's own
code.

#### Scenario: Assigning a user-defined type
- **WHEN** one user-defined-type value is assigned to another
- **THEN** the target is an independent copy, and later changes to it do not affect the source

#### Scenario: Arrays of user-defined types
- **WHEN** a module or procedure declares an array of a user-defined type
- **THEN** each element owns a fresh record, including its nested records and array fields
- **AND** whole-element stores and reads used in assignments copy every field independently
- **AND** ReDim Preserve retains surviving records and initializes new ones, while plain ReDim resets them
- **AND** Erase resets fixed-array elements and deallocates a dynamic array

#### Scenario: A record element passed ByRef
- **WHEN** an array element is passed to a UDT parameter ByRef
- **THEN** writes to its fields reach the element during and after the call
- **AND** ReDim, ReDim Preserve and Erase of its containing array raise error 10 during the call

#### Scenario: Array fields in a record
- **WHEN** a Type contains a fixed array with literal or resolved constant-expression bounds, or a dynamic array field
- **THEN** indexed reads and writes use the subscripts, and whole-array field assignments use the array-variable store rules
- **AND** inverted Type-field bounds raise "Range has no values"
- **AND** array fields declared As New follow interpreter-core's requirement "Type arrays and array fields execute the measured remaining cases" ([#4925](https://github.com/hexide-io/HexIDE/issues/4925))

#### Scenario: Constant bounds in a Type field
- **WHEN** a standard module's or class's declaration walk reaches a Type with nonliteral field bounds
- **THEN** the engine SHALL check and evaluate them there, in source order, using the declaration environment
- **AND** preceding Consts, Enum members and expressions of them size the fields as measured in [#4595](https://github.com/hexide-io/HexIDE/issues/4595)
- **AND** a later Const or a variable raises "Constant expression required"
- **AND** allocation of an unresolved Type first runs its standard module's declarations if they have neither run nor started
- **AND** an allocation before its own module's Type declaration resolves the bounds using Consts above the Type for Private Types and for Public Types in standard modules ([#4734](https://github.com/hexide-io/HexIDE/issues/4734), [#4907](https://github.com/hexide-io/HexIDE/issues/4907))
- **AND** otherwise unresolved allocation refuses explicitly with #4907 rather than using placeholder values

#### Scenario: Object array fields in a record
- **WHEN** a Type declares a fixed or dynamic array of a project class, Object or Collection
- **THEN** its allocated elements start as Nothing, and Set stores through the array's declared-class check
- **AND** an unrelated class raises error 13 without replacing the element
- **AND** record copies own independent arrays sharing counted object references
- **AND** Erase resets fixed fields retaining bounds, frees dynamic fields, and releases held objects
- **AND** a local record releases its objects at scope exit, and shared objects terminate only when their last reference is released

These behaviours are measured native and p-code in [#4596](https://github.com/hexide-io/HexIDE/issues/4596), rows 1–14.

#### Scenario: For Each over a UDT array
- **WHEN** execution reaches For Each over an array of a user-defined type
- **THEN** it raises the measured VB6 compile refusal rather than enumerating records

### Requirement: Classes SHALL support creation, lifetime callbacks, properties and events
The engine SHALL support declaring class modules, creating instances, running initialization and termination
callbacks, defining properties with distinct read, assign and object-assign forms, and declaring, raising and
handling events.

#### Scenario: Creating and releasing an instance
- **WHEN** an object is created and later goes out of reference
- **THEN** its initialization callback runs at creation and its termination callback runs when the last
  reference is released

#### Scenario: Assigning a value versus an object
- **WHEN** a property is assigned
- **THEN** the value form and the object-reference form are distinguished as VB6 distinguishes them

#### Scenario: Raising an event
- **WHEN** a class raises an event and a handler is bound to that source
- **THEN** the handler runs synchronously before the raising procedure continues

These are the constructs the object idiom is made of, and they are not separable in practice: a class without
a termination callback cannot express cleanup, and properties without the distinction between assigning a
value and assigning an object reference get the common case wrong in a way that only shows up with objects.

### Requirement: A predeclared class name SHALL hold a lazy default instance

A class whose header declares `VB_PredeclaredId = True` SHALL expose a shared default instance through
its class name. First use SHALL initialize it; explicit `New` SHALL create an independent instance.

#### Scenario: First use of the predeclared class name
- **WHEN** a program first uses the predeclared class name
- **THEN** first use initializes the shared default instance

#### Scenario: Explicit creation of an instance
- **WHEN** a program uses explicit `New` on the predeclared class
- **THEN** explicit `New` creates an independent instance

These outcomes are measured in [#2555](https://github.com/hexide-io/HexIDE/issues/2555), native and p-code agreeing.

### Requirement: A predeclared default instance SHALL live until program end or assignment to Nothing
Setting the name to Nothing SHALL release it, and the next read SHALL create another instance with
fresh fields, including a read by `Is Nothing`. The default instance SHALL live until program end.

#### Scenario: Recreating the default instance
- **GIVEN** the predeclared class's Long field Value holds 5
- **WHEN** the program sets the class name to Nothing and then tests the name with `Is Nothing`
- **THEN** the old instance terminates, a new one initializes, the test returns False, and Value is zero

### Requirement: Object lifetime SHALL follow reference counting, including its consequences
Termination SHALL be driven by reference counting, and a cycle of references SHALL NOT be collected.

#### Scenario: Releasing the last reference
- **WHEN** the last reference to an object is released
- **THEN** its termination callback runs at that point rather than at some later time

#### Scenario: A cycle of references
- **WHEN** two objects reference each other and both go out of scope
- **THEN** neither terminates, matching the original product

Reference counting is what makes termination deterministic, which is the property VB6 code depends on when
it releases a resource in a termination callback. Its known consequence is that a reference cycle never
reaches zero and its members never terminate. That is left as it is, because it is what VB6 does — adding
cycle collection would be both a large piece of machinery and a divergence from the product being
reproduced.

### Requirement: Limits SHALL be the real ones, reported as VB6 errors
Where a program exhausts a genuine physical resource, the engine SHALL report it as the corresponding VB6
error rather than terminating, and SHALL NOT impose limits that exist only as artefacts of the original
product's era.

#### Scenario: An era-specific limit of the original product
- **WHEN** a program exceeds a limit that existed only because of how the original product was built
- **THEN** the engine does not impose it

#### Scenario: Exhausting a real resource
- **WHEN** a program exhausts a genuinely finite resource
- **THEN** the condition is reported as the VB6 error for it, so the program can trap it

The two halves are easy to confuse. A finite call stack and a finite address space are real, and VB6 has
errors that name them, so hitting one should look to the program exactly as it looked in VB6. A cap on
nesting depth or module length is not real — it was an implementation limit of a 1998 product, and
reimposing it would be reproducing an inconvenience rather than a behaviour.
