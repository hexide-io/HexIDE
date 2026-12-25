## `Open`, and a file another program has open (2026-12-25, #8723)

**The probe.** A `Sub Main` with 37 `Open` statements, every mode with every lock clause, and `Access Read` and `Access Write` for
Binary and Random. It writes `Err.Number` to a second file, and holds its file open until it's told to end. A second program
opens the same file through .NET, before or after. SP6 on Windows 10, on a local NTFS disk. **Native code and p-code agree in every
row.**

- **"Error while held":** the other program had the file open first, sharing everything, to read, to write, or both.
- **"Others may":** the probe had it open first, and the other then opened it, sharing everything.
- **"Opens it to":** what the probe holds the file for, read from what the other had to share to get in.

| `Open path …` | Error while held to read, write, both | Others may read, write | Opens it to |
|---|---|---|---|
| `For Input` | none, none, none | yes, yes | read |
| `For Input Shared` | none, none, none | yes, yes | read |
| `For Input Lock Read` | **70**, none, **70** | no, yes | – |
| `For Input Lock Write` | none, **70**, **70** | yes, no | – |
| `For Input Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Output` | none, none, none | yes, yes | write |
| `For Output Shared` | none, none, none | yes, yes | write |
| `For Output Lock Read` | **70**, none, **70** | no, yes | – |
| `For Output Lock Write` | none, **70**, **70** | yes, no | – |
| `For Output Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Append` | none, none, none | yes, yes | read and write |
| `For Append Shared` | none, none, none | yes, yes | read and write |
| `For Append Lock Read` | **70**, none, **70** | no, yes | – |
| `For Append Lock Write` | none, **70**, **70** | yes, no | – |
| `For Append Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Binary` | none, none, none | yes, yes | read and write |
| `For Binary Shared` | none, none, none | yes, yes | read and write |
| `For Binary Lock Read` | **70**, none, **70** | no, yes | – |
| `For Binary Lock Write` | none, **70**, **70** | yes, no | – |
| `For Binary Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Random` | none, none, none | yes, yes | read and write |
| `For Random Shared` | none, none, none | yes, yes | read and write |
| `For Random Lock Read` | **70**, none, **70** | no, yes | – |
| `For Random Lock Write` | none, **70**, **70** | yes, no | – |
| `For Random Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Binary Access Read` | none, none, none | yes, yes | read |
| `For Binary Access Read Shared` | none, none, none | yes, yes | read |
| `For Binary Access Read Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Binary Access Write` | none, none, none | yes, yes | write |
| `For Binary Access Write Shared` | none, none, none | yes, yes | write |
| `For Binary Access Write Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Random Access Read` | none, none, none | yes, yes | read |
| `For Random Access Read Shared` | none, none, none | yes, yes | read |
| `For Random Access Read Lock Read Write` | **70**, **70**, **70** | no, no | – |
| `For Random Access Write` | none, none, none | yes, yes | write |
| `For Random Access Write Shared` | none, none, none | yes, yes | write |
| `For Random Access Write Lock Read Write` | **70**, **70**, **70** | no, no | – |

- **No clause is `Shared`.** VB6 shares reading and writing, in all five modes.
- **`Lock Read` denies others reading, `Lock Write` writing, `Lock Read Write` both,** and nothing else.
- **70, Permission denied, is the only error,** and it comes when another program already does what the lock would deny.
- **`Append` opens to read and write,** and `Output` to write alone. Binary and Random ask for both unless `Access` says less.
- **So two programs can append to one file at the same time,** if neither has a lock clause. Who writes where wasn't measured.

The last column has a dash where a lock hides it from this probe.

### When the other program shares only part

The same 37 statements, while the other program holds the file and shares less than everything. Native code and p-code agree again.

| `Open path …` | It reads, and shares reading | reads, shares writing | writes, shares reading | writes, shares writing | does both, shares nothing | does both, shares both |
|---|---|---|---|---|---|---|
| `For Input` | none | **70** | none | **70** | **70** | none |
| `For Input Lock Read` | **70** | **70** | none | **70** | **70** | **70** |
| `For Input Lock Write` | none | **70** | **70** | **70** | **70** | **70** |
| `For Input Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Output` | **70** | none | **70** | none | **70** | none |
| `For Output Lock Read` | **70** | **70** | **70** | none | **70** | **70** |
| `For Output Lock Write` | **70** | none | **70** | **70** | **70** | **70** |
| `For Output Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Append` | **70** | none | **70** | none | **70** | none |
| `For Append Lock Read` | **70** | **70** | **70** | none | **70** | **70** |
| `For Append Lock Write` | **70** | none | **70** | **70** | **70** | **70** |
| `For Append Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Binary` | none | none | none | none | **70** | none |
| `For Binary Lock Read` | **70** | **70** | none | none | **70** | **70** |
| `For Binary Lock Write` | none | none | **70** | **70** | **70** | **70** |
| `For Binary Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Random` | none | none | none | none | **70** | none |
| `For Random Lock Read` | **70** | **70** | none | none | **70** | **70** |
| `For Random Lock Write` | none | none | **70** | **70** | **70** | **70** |
| `For Random Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Binary Access Read` | none | **70** | none | **70** | **70** | none |
| `For Binary Access Read Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Binary Access Write` | **70** | none | **70** | none | **70** | none |
| `For Binary Access Write Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Random Access Read` | none | **70** | none | **70** | **70** | none |
| `For Random Access Read Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |
| `For Random Access Write` | **70** | none | **70** | none | **70** | none |
| `For Random Access Write Lock Read Write` | **70** | **70** | **70** | **70** | **70** | **70** |

`Shared` answers as no clause does, in all nine modes with it.

- **`Binary` and `Random` take what they can get.** Without an `Access` clause they open beside a program that shares only reading, and
  beside one that shares only writing. Within one program they ask for both, then for writing, then for reading
  (`random-and-binary-files-get-put-and-len.md`), and the same order explains these rows.
- **`Append` asks for both and makes do with writing.** It opens beside a program that shares only writing, not beside one that shares only
  reading.
- **With an `Access` clause there's no second try.**

What such a handle can then do, a `Put` on one that only reads for example, wasn't measured across programs.

**Not measured:** `Access` in Input, Output and Append, a read-only file, a network drive, `Lock #` and `Unlock #` against another
program, and a second `Open` in the same program (`sequential-files.md`, `random-and-binary-files-get-put-and-len.md`).
