## ADDED Requirements

### Requirement: A native call SHALL run only where the host enables it
A program's `Declare`d function SHALL be called only in a process whose host enables native calls. Only a runner or a
standalone program's process SHALL enable them, and only when it is a 32-bit process running VB6 code. The IDE's process
SHALL NOT enable them, and SHALL NOT load a program's library.

#### Scenario: A Declare in the IDE's process
- **WHEN** a program's code calls a `Declare`d function in the IDE's process
- **THEN** it is refused as today, and no library is loaded

#### Scenario: A 64-bit process
- **WHEN** a 64-bit runner reaches a call to a `Declare`d function in VB6 code
- **THEN** the call is refused with an error naming #6383 and the process's bitness, and nothing is called

### Requirement: A native call SHALL raise VB6's errors for a missing library or entry point
A call whose library can't be loaded SHALL raise error 53, "File not found: " followed by the library as declared. A call
whose library loads without the entry point SHALL raise error 453, "Can't find DLL entry point " followed by the alias or
name, " in ", and the library as declared.

#### Scenario: A missing library
- **WHEN** a program calls a function declared in `Lib "hexide-nosuch.dll"`
- **THEN** error 53 is raised with "File not found: hexide-nosuch.dll"

#### Scenario: A missing entry point
- **WHEN** a program calls a function declared in `Lib "kernel32"` under a name kernel32 doesn't export
- **THEN** error 453 is raised, naming the entry point and kernel32

### Requirement: Arguments SHALL cross as VB6 passes them, for every measured kind
A native call SHALL pass each argument and read each result by the rules the oracle measured for its type and passing. A
`ByRef` argument SHALL be seen by the caller with what the callee wrote. A kind of argument or result not yet measured
SHALL be refused with an error naming #6383, and SHALL NOT be passed by a guessed rule.

#### Scenario: QueryPerformanceCounter
- **WHEN** a program calls `QueryPerformanceCounter(c)` with `c As Currency`, declared `ByRef`
- **THEN** the call returns non-zero and `c` holds the counter divided by 10,000

#### Scenario: An unmeasured argument kind
- **WHEN** a program passes an argument kind the oracle hasn't measured
- **THEN** the call is refused with an error naming #6383, and the library isn't called

### Requirement: Err.LastDllError SHALL report the native call's last error
After a native call, `Err.LastDllError` SHALL hold the system error code the call left.

#### Scenario: A failed file query
- **WHEN** a program calls `GetFileAttributesA` on a path that doesn't exist
- **THEN** `Err.LastDllError` is 2

### Requirement: A pointer identity SHALL NOT reach a library as a usable address
In a process that enables native calls, the identities `VarPtr` and `StrPtr` return SHALL lie in an address range that
the process reserves with no access, so that a library reading or writing through one faults instead of changing
memory.

#### Scenario: CopyMemory through VarPtr
- **WHEN** a program passes `VarPtr(x)` by value, as the argument's whole expression, to a `Declare`d function
- **THEN** the call is refused before the library is called, with an error naming the follow-up issue

#### Scenario: An identity held in a variable
- **WHEN** a program passes a `Long` that holds a `VarPtr` identity to a library that writes through it
- **THEN** the program's runner ends with an access violation, and no other memory changes

### Requirement: A library SHALL be searched for in the program's folder and the system's directories only
A `Declare`'s library SHALL be looked for in the program's folder and then in the system's directories. It SHALL NOT be
looked for in HexIDE's installation folder, the current directory or `PATH`, even where VB6 would have found it there.

#### Scenario: A DLL planted beside HexIDE
- **WHEN** a library of the declared name exists only in HexIDE's installation folder
- **THEN** the call raises error 53 and that library is not loaded

#### Scenario: A DLL planted in the current directory
- **WHEN** a library of a name the project's `Lib` uses exists in the current directory, and another in the program's
  folder
- **THEN** the one in the program's folder is loaded, and the one in the current directory never is

#### Scenario: A relative path with a directory
- **WHEN** a `Declare` names `Lib "sub\x.dll"`
- **THEN** the library is looked for in the program's folder's `sub` directory only
