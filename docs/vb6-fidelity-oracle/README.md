# VB6 fidelity oracle — behaviour verified against `vb6.exe`

This folder records VB6's behaviour as measured against the real `vb6.exe`, for any VB-family engine HexIDE hosts.
HexIDE's in-box interpreter, the first of them, aims for **runtime-execution fidelity**: it reproduces VB6's *observable* behaviour
without depending on `MSVBVM60.DLL` (see the CST-not-AST boundary in `CLAUDE.md`). The only trustworthy source
of truth for "what does VB6 actually do here" is **the real compiler**. This document records the facts pinned
against real `vb6.exe` during the interpreter type-system build-out (interpreter-core Phase 2), plus the
**harness** for running the oracle cleanly — future phases (intrinsics: `CInt`/`CLng`/`CDate`/`Format`/`Rnd`;
date functions; graphics) should extend it the same way.

> **Why this matters:** the oracle repeatedly overturned "documented" assumptions. Building from memory / the
> language reference alone would have shipped several wrong behaviours (see *Assumptions overturned* below).

- [A UserControl's focus and access keys](usercontrol-focus-and-keys.md) — #1631 part B, SP6 native and p-code, real keystrokes.
- [Ambient's LocaleID under other user locales, and DisplayName on a control-array element (2026-11-16, #4149, SP6)](ambients-localeid-and-a-control-array-elements-displayname.md#ambients-localeid-under-other-user-locales-and-displayname-on-a-control-array-element-2026-11-16-4149-sp6)
- [A UserControl’s extender members at run time](usercontrol-extender-members.md) — #1631 part A, SP6 native and p-code; includes the supervisor’s handle decision.
- [Key events](key-events.md) — #2325, real input, SP6 native and p-code.
- [A Timer’s default Interval](timer-default-interval.md) — #2068, SP6 native and p-code.

---

## The oracle

- **Binary:** `C:\Program Files (x86)\Microsoft Visual Studio\VB98\VB6.EXE` (the Basic provider's `Vb6Toolchain`
  auto-discovers it; the `VB6_EXE` env var overrides). Windows + a VB6 install required — this is a dev-time
  fidelity check, not part of the shipped product. The install does **not** have to be on your own machine:
  see [the scripted harness](#the-scripted-harness--scriptsvb6-oracleps1), which drives a copy in a Hyper-V
  guest just as happily.
- **Method:** compile a tiny `Sub Main` console-less program with `VB6.EXE /make`, run the produced `.exe`, and
  read back a file it wrote with `TypeName(expr)` + the value for each case.

### Which VB6 the oracle is (#1524)

**Until 2026-10-23 the oracle was VB6's original release, with an SP6-level runtime. From 2026-10-24 it is SP6
throughout.** Sections dated before 2026-10-24 that call the oracle "6.00.8176 (the original release)" were wrong about the compiler.
6.00.8176 is the original release build, and every other file in the guest's VB98 folder agreed. They now say "the
original release". SP6 went in on 2026-10-24, from the Microsoft-signed `Vs6sp6B.exe` the maintainer supplied, and the
`VisualStudio\6.0\ServicePacks` key now reads `latest = 6`.

| File | Until 2026-10-23: the original release | From 2026-10-24: SP6 |
|---|---|---|
| `VB6.EXE`, the IDE and `/make` | 6.00.8176 | **6.00.9782** |
| `VBA6.DLL`, the engine the IDE runs code with | 6.0.8169 | **6.0.9782** |
| `C2.EXE`, the native code generator | 12.00.8041.0 | **12.00.8783.0** |
| `LINK.EXE` | 6.00.8168.0 | **6.00.8447.0** |
| `MSVBVM60.DLL` (SysWOW64), the runtime a built EXE runs on | 6.00.9848, SP6-level, supplied by Windows | 6.00.9848, unchanged |

**So which build a row measured depends on what it read**, not on its date alone:

- **What a built EXE printed at run time**, native or p-code, came from MSVBVM60 6.00.9848, which SP6 did not change.
  Those rows stand as written, whenever they were measured.
- **A compile error** comes from VB6.EXE and VBA6.DLL, not the runtime, even when the program was built with `/make`.
  Before 2026-10-24, that was the release build.
- **Anything run in the IDE** (`/runexit`, the Immediate window, `Debug.Assert`, break mode, the reset prompt), and
  everything the designer drew or saved, ran on the release VB6.EXE and VBA6.DLL before 2026-10-24.
- **Native code** came from the release C2.EXE and LINK.EXE before 2026-10-24. Where a native result could depend on
  code generation rather than the runtime, the row measured the release build.

Measuring the release-build rows again on SP6 is #1663, and what it has measured so far is below. A row SP6 changes
keeps both answers, since a release-versus-SP6 difference is a finding in its own right. The release state is kept as
the Hyper-V checkpoint *VB6 6.00.8176 release, before SP6 (#1524)*, so a comparison can still be made. A section
measured from 2026-10-24 on names the SP6 builds.

#### Measured again on SP6 (2026-10-24, #1663)

**One property changed, and nothing else.** A new Data control's `Connect` is `"Access 2000;"` on SP6, where the
release build wrote `"Access"` (*The size of a control added from the toolbox*, #1473). Every other row below gave the
release build's answer, compile errors, the IDE and the designer included. There were five kinds of run.

**Every probe project kept from the sections below, rebuilt with `/make` on SP6: 2,572 projects**, native and p-code.
- Each printed what it printed on the release build, line for line, and each compile error was the same message at the
  same line.
- 2,550 were compared with their release-build logs by script. The other 22 had no saved log and were read against their
  section's tables instead: #1386's and #1431's compiled probes, two of #435's, and #1471's text-compare probe.
- Two draft folders of #1562's, superseded a minute after they were made, and three of #1471's bisection projects were
  left out.
- **So the compile-error tables stand**: *Named arguments* (#1465), *CVar* (#1466) and *Too few arguments to an
  intrinsic* (#1512) among them. So do the native-code rows of every section here.
- A rerun has to give a probe its rig back:
  - #1562's settings probes read registry keys its harness seeds first;
  - #1521's locale probe runs under de-DE.
  Without those, each differed, and with them each was identical.

| Section | Projects |
|---|---|
| Named arguments (#1465) | 686 |
| Conditional compilation (#1112) | 360 |
| Collection (#1471), with *An empty Collection, and assigning an item* (#1492) | 220 |
| A name declared twice (#1622, #1499) | 178 |
| The intrinsics signature help had no entry for (#1475) | 144 |
| DefType: default typing by first letter (#169) | 102 |
| Too few arguments to an intrinsic (#1512) | 100 |
| Static (#1491) | 88 |
| As New (#435) | 72 |
| A D exponent in a source literal (#1611) | 72 |
| Random and Binary files, Get, Put and Len (#1646) | 58 |
| A numeric literal ending in its point (#1615) | 52 |
| Indexing a call's result (#1476) | 42 |
| GetSetting, SaveSetting, DeleteSetting and GetAllSettings (#1562) | 39 |
| Chr, Asc, ChrW and AscW (#1134) | 38 |
| LOF, Loc, Seek and the Input function (#1645) | 38 |
| A Let into an array variable (#998, #1588) | 26 |
| Write # and Input # (#1521) | 22 |
| StrComp, StrConv, Environ, Switch and Error() (#1560) | 21 |
| A Const declared with a type character (#1614) | 21 |
| ReDim Preserve (#1459) | 20 |
| InStr and InStrRev at the ends, and Option Compare Text (#1567) | 18 |
| CVar (#1466) | 16 |
| IIf and Choose (#1461) | 16 |
| A String read as a Date (#967) | 16 |
| Like (#1547) | 14 |
| An array element passed ByRef (#1455) | 14 |
| A control's Name and Index, at run time (#1431) | 14 |
| A UDT field passed ByRef (#1451) | 12 |
| When Err is cleared, and what a running handler traps (#877) | 12 |
| A Let into an object variable (#1493) | 10 |
| `Like` in `#If` and `#Const` (#1598) | 7 |
| A Function's return, converted where it is assigned (#1444) | 6 |
| A member indexed through its object (#1386) | 4 |
| An undeclared variable passed ByRef (#1505) | 4 |
| A store into a UDT field (#221) | 2 |
| Print # and the ANSI best fit (#1511) | 2 |
| Filesystem (#1561) | 2 |
| `Time`, and eight Dies rows that already ran (#1633) | 2 |
| CCur and CDec of a String (#1531), recorded on the issue | 2 |

**The IDE, with `/runexit` in session 0.** *Debug.Assert* (#1467): all 25 IDE runs. Each logged what it logged on the
release build, waited where it waited (break mode) and exited with the same code. Its compile errors and its compiled EXE
were rebuilt too.

**A spot check of IDE rows whose probes were not kept.**
- **The programs.** 17, rebuilt from the tables of *An object used as a value* (#174), *Resume Next into a block*
  (#839), *What a condition is* (#847), *Overflow edges* (#234), *A String in arithmetic* (#1047) and *An unhandled
  run-time error* (#1011). Each was run native, as p-code and in the IDE.
- **The result.** Every one gave its table's answer in each mode. That includes every row where native code and the IDE
  differ:
  - For's order of evaluation, and a raised start, limit or step;
  - Select Case on a selector that raises, or on an object with no default member;
  - unary minus at a type's minimum;
  - `Debug.Print k`, which raises 438 only in the IDE;
  - a class's unhandled error under *Break in Class Module*: the run stops in the class in the IDE, and the caller's
    handler catches it when compiled.
- **Measured for the first time:** a p-code build drops `Debug.Print k` as native code does, so it raises nothing there.

**The console: the Immediate window, the reset prompt and Save Project As.**
- *A `?` line in the VB6 IDE's Immediate window* (#1386): every row the same. Three rows were measured for the first
  time, and that section now carries them.
- *The reset prompt* (#1329): the three scripts behind its tables, run again. Each step logged the same windows, owners,
  texts, buttons and enabled states, and the same mode and Timer behaviour, as on the release build.
- *What Save Project As does to the paths in a project file* (#1406) and *Where and how VB6 writes a project's
  description* (#42): every project file VB6 saved is byte-identical to the release build's.

**The designer and the IDE's saves,** run again on the console with each section's own rig. Where a section had been
driven by hand, its steps were replayed from the console agent's log.

| Section | SP6 |
|---|---|
| *What VB6's Properties window lists for a UserControl and a PropertyPage* (#1585) | the same: 51 and 33 rows, every capture byte-identical |
| *What VB6's Add Form saves* (#1532) | the same: every saved file byte-identical |
| *A control VB6 knows and HexIDE carries stacks with the rest* (#1498) | the same saves, byte-identical; that section records what SP6's IDE does on opening VB6's Web Browser template |
| *The size of a control added from the toolbox* (#1473) | every size and position the same; a new Data control's `Connect` is `"Access 2000;"`, not `"Access"` |
| *The name VB6's designer gives a new control* (#540) | the same, every row |
| *Make Project Group* (#746) | the same |
| *The TabIndex a new or pasted control takes* (#925) | the same: the save is byte-identical |
| *Where VB6's designer puts a control's block* (#1481) | the same: every control block |
| *Drawn in the VB6 IDE's designer* (#926) | the same, every row |
| *Member attributes: where VB6 attaches them, and what its IDE writes* (#273) | the same: every hand-written shape, 22 of them and then [the other eleven](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#on-sp6-the-eleven-shapes-left-2026-12-22-1675-ide-sp6), and every save in *Which saves write a module*, two files to the release build's hash; the Procedure Attributes dialog's rows not run again ([on SP6](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#on-sp6-the-load-and-save-shapes-and-which-saves-write-a-module-2026-11-21-1675-ide-sp6)) |
- [A local of the stale name changes nothing (2026-11-21, #1013, IDE, SP6)](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#a-local-of-the-stale-name-changes-nothing-2026-11-21-1013-ide-sp6)
- [In a class module, too (2026-11-23, #1013, IDE, SP6)](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#in-a-class-module-too-2026-11-23-1013-ide-sp6)
- [File > Make after a retype, with no save (2026-11-22, #749, IDE, SP6)](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#file--make-after-a-retype-with-no-save-2026-11-22-749-ide-sp6)

**#1675's interpreter rows, rebuilt from their sections' tables (2026-11-21).** Each project was built with `/make` as native code and as p-code, and run in vb6.exe's IDE with `/runexit`, all on the guest's console. All three modes logged the same lines in every project.
- **_Unload Me_ (#973): all five IDE probes give their table's answer.** They are:
  - `Unload Me` and the statements after it;
  - a WM_CLOSE, refused and then allowed;
  - `Unload Me` in the startup form's Load;
  - the 364 at `Form2.Show`, with `Forms.Count` 1;
  - a refusal in Load.

  The refusal in Load also raised Paint after Resize and Activate. The console draws the form, where session 0 doesn't.
- **_Several forms_ (#822): the modal probes 6a and 6b and section 7's run's-end probes give their table's answer,** with the Terminate order as #2496 corrected it.
  - The modal probes: Form1's Timer ticked under the modal form, 4 to 6 times in each mode, with `Form1.Enabled` False. The statement after `Show vbModal` ran after the handler that unloaded or hid Form2 had returned.
  - The run's-end probes: Sub Main showing a form, loading one hidden, and showing one modally; and the last visible form unloading while another stays loaded.
  - **The Terminates at the run's end come in the order the project file lists the forms, not the order they were created,** as #2496 and #2497 found on 2026-10-28. This is now confirmed in the IDE too.
    - Forms created as Form3, Form1, Form2, in a project listing Form1, Form2, Form3, terminated Form1, Form2, Form3.
    - Created as Form1, Form3, Form2, in a project listing Form3, Form2, Form1, they terminated Form3, Form2, Form1.
    - The section's first wording, creation order, came from probes that made their forms in the project's order, so they couldn't tell the two apart.
- **_The App object_ (#136): its F5 column holds in the IDE.**
  - `App.Title` is `TitleKey`, with no closing quote, as #1483 found.
  - `App.EXEName` is the `.vbp`'s name (`Project1`), not `ExeName32` or `Name`.
  - `App.Path` is the project's folder.
  - `App.ProductName` is empty.
  - `App.PrevInstance` is False.
  - The version is 1.0.0, and the four version strings are empty.

**Measured, with nothing to find:**
- *The reset prompt*'s rows with *Notify Before State Loss* changed: there are none. VB6 has no such option, on SP6 as on the release build. Its six Options pages were read on 2026-11-21 (#1675). The option belongs to the Office VBA editor.

**Not measured again** (#1675): the IDE rows of other sections whose probes were not kept, beyond the spot check,
#1675's interpreter rows above, and #273's save rows in the table; and #273's Procedure Attributes dialog rows.

### Installing VB6 SP6 on Windows on Arm (2026-12-05)

**VB6 6.0 SP6 installs and builds on Windows 11 on Arm, but only by running `acmsetup.exe` directly.** The usual route
fails at both steps:
- **The VB6 disc:** `SETUP.EXE` reported "error launching acmboot.exe", then Setup Error 544.
- **SP6:** `setupsp6.exe` gave "not a valid application".

Both `acmboot.exe` and `setupsp6.exe` are 16-bit NE executables, read from their headers. Windows on Arm has no NTVDM to
run them: the guest has no `NtVdm64` registry key. Neither program does anything but start `acmsetup.exe`, with the
command line in `acmboot.lst` or `setupsp6.lst`. `acmsetup.exe` is 32-bit, so Windows' x86 emulation runs it.

**Where it was measured:** a Parallels Desktop Pro 27.1.0 guest on an Apple silicon Mac mini, running Windows 11
Enterprise Arm64, build 26300.9974, with 4 vCPUs and 8 GB. The media were the VB6 Enterprise disc (`VB98ENT.STF`) and
the Visual Studio 6.0 SP6 disc, each mounted as `D:` in turn.

1. **VB6,** run interactively and elevated:

   ```
   D:\Setup\acmsetup.exe /Z bboard.dll /T VB98ENT.STF /S D:\
   ```

   Afterwards `VB6.EXE` read 6.00.8176 and `VBA6.DLL` 6.0.8169, the release build. `MSVBVM60.DLL` in SysWOW64 was
   Windows' own 6.00.9848, and setup had put 31 OCXs there.
2. **SP6,** silently. First extract VB6's package from the SP6 disc's folder for the base install's language: the disc
   carries `de-de` and others beside `en-us`. Then run the package's own `acmsetup.exe`:

   ```
   <SP6 disc>\en-us\Vs6sp6B.exe /Q /T:C:\ODT\sp6 /C
   C:\ODT\sp6\acmsetup.exe /T sp698vbo.stf /n "" /o "" /S C:\ODT\sp6 /Q1 /b1
   ```

   It ran as SYSTEM and took 6 seconds. Afterwards `VB6.EXE` and `VBA6.DLL` read 6.00.9782, the SP6 builds in the
   table above. `HKLM\SOFTWARE\WOW6432Node\Microsoft\VisualStudio\6.0\ServicePacks` read `latest = 6`.

**The smoke test:** a Standard EXE whose one module's `Sub Main` writes `App.EXEName`, `TypeName(1 + 1&)`, `Sqr(2)`,
`0.1 + 0.2 = 0.3` and `CDbl("1.5") * 3` to a file. It was built with `VB6.EXE /make <vbp> /outdir <dir> /out <log>` and
run as SYSTEM, in session 0.

| Build | `/make` | The four values it wrote |
|---|---|---|
| Native code (`CompilationType=0`) | exit 0 in 1.6 s: "Build of 'native.exe' succeeded" | `Long`, `1.4142135623731`, `False`, `4.5`; the EXE exited 0 |
| P-code (`CompilationType=-1`) | exit 0 in 0.2 s: succeeded | the same four |

Everything in this chain is x86 code under emulation, and nothing is Arm-native. The guest is kept as the Parallels
snapshot *vb6-sp6-2026-12-05*.

**Not checked:**
- The VB6 IDE used interactively, beyond setup.
- HexIDE's Make and Run with VB6 from its `win-arm64` build.
- Any oracle row. The rows in these pages were measured on the x64 guest. This guest has run only the smoke test.

### Reaching the VB6 *IDE*, not just the compiler (2026-09-20)

Everything above answers "what does VB6 **accept**", which `VB6.EXE /make` can do with no desktop at all.
"What does VB6 **write**" needs the IDE, and the IDE needs a window — which the obvious route does not
give you.

**The trap.** A GUI process started through PowerShell Direct lands in the guest's **session 0**. It has no
window (`MainWindowHandle` is `0`, `MainWindowTitle` empty) and `AppActivate` reports the process as not
found, so SendKeys reaches nothing. Nothing about this is visible from the host: the process starts, stays
running, and does nothing.

**It displays no form either.** A compiled program run there reads `Visible` False after `Show`. So a row whose
result depends on a form being displayed measures a hidden form instead. Three sections, two of *Several forms*
and one of *A form's Resize, Activate and Deactivate*, were overturned that way (#4744). Run such rows on the console.

**What works, in two parts.** First there has to be a console session at all — on a VM nobody logs into,
there is none (`query user` answers `No User exists for *`). Autologon provides one:

```powershell
$k = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
Set-ItemProperty $k -Name AutoAdminLogon    -Value '1'
Set-ItemProperty $k -Name DefaultUserName   -Value '<guest account>'
Set-ItemProperty $k -Name DefaultDomainName -Value '<guest computer name>'
New-ItemProperty  $k -Name DefaultPassword  -Value '<password>' -PropertyType String -Force
```

**Restart from inside the guest** (`shutdown /r`), never with `Restart-VM`. That is not a preference: a
host-side restart discarded every one of these writes, twice, and the reverted values read exactly like
Windows rejecting the logon and disabling autologon itself — the wrong diagnosis, and a convincing one. The
registry hive had simply not been flushed. `RegistryKey.Flush()` before restarting is belt and braces.

Then run the GUI work **in** that session, which is the part that needs care.

**Do not drive it with a per-step interactive scheduled task.** That is the obvious route, it is what this
section used to recommend, and it is the one that fails. It worked once, immediately after the autologon
reboot. Later the same task stopped running: `schtasks /run` reported success, `TaskScheduler/Operational`
logged **325** (queued) and **110** (launched) and then *nothing* — no 129, no 200, no failure event — and
the action never executed. A trivial control task (`cmd /c echo hi > C:\probe\hello.txt`) behaved
identically, which is what ruled out the probe script. From PowerShell Direct the guest looked entirely
healthy: `query session` reported `console  <account>  1  Active`, Explorer was running in session 1, and
`LogonUI` was not.

**The cause was visible only from the host.** Hyper-V hands out the guest's framebuffer with no cooperation
from inside it:

```powershell
$vm  = Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_ComputerSystem -Filter "ElementName='Win10'"
$set = Get-CimAssociatedInstance -InputObject $vm -ResultClassName Msvm_VirtualSystemSettingData |
       Where-Object VirtualSystemType -like 'Microsoft:Hyper-V:System:Realized'
$svc = Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_VirtualSystemManagementService
$r = Invoke-CimMethod -InputObject $svc -MethodName GetVirtualSystemThumbnailImage -Arguments @{
    TargetSystem = [Microsoft.Management.Infrastructure.CimInstance] $set
    WidthPixels  = [uint16] 1024
    HeightPixels = [uint16] 768
}
# $r.ImageData is raw RGB565, row-major. Copy it row by row into a Format16bppRgb565 Bitmap
# (mind the stride, which is not width * 2) and save it as PNG.
```

The console was sitting on the **OOBE privacy wizard** — *"Let Microsoft and apps use your location"* —
which Windows layers over the desktop on a first interactive sign-in. The session was genuine and the shell
was running underneath it, but nothing a new process did could reach the screen. **Reach for the framebuffer
first whenever a guest looks alive from PowerShell Direct and behaves as though it is not.** It is one call,
and it answers a question no amount of probing from inside the guest will.

Suppress the wizard before it costs a second session:

```powershell
New-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\OOBE' -Name DisablePrivacyExperience `
                 -Value 1 -PropertyType DWord -Force
```

**Then start one long-lived agent at logon, rather than a task per step.** A `.vbs` in the account's Startup
folder launches it with no console window:

```vbs
CreateObject("WScript.Shell").Run "powershell -NoProfile -ExecutionPolicy Bypass -File C:\probe\agent.ps1", 0, False
```

`agent.ps1` loops: write a heartbeat, look for an action file, perform the action it names, append to a log,
repeat. The host drops an action in and tails the log. Beyond working at all, this beats the task on three
counts — the interactive session is established once instead of per step; an `exec:<powershell>` action lets
the rig itself be changed without another reboot; and the heartbeat distinguishes *the agent is not running*
from *the action ran and did nothing*, which the task route could not.

Three traps in the agent, all measured:

- **Register exactly one autostart.** A Startup-folder shim *and* an `HKCU\…\Run` value both fire, and two
  pollers then race for the same action file.
- **Round-trip anything the rig compares against itself.** The inventory writer and reader disagreed about
  one character:

  ```powershell
  '{0}`t{1}' -f $k, $v     # single-quoted: a literal backtick followed by t
  $line.IndexOf("`t")      # double-quoted: a real tab
  ```

  So every baseline loaded empty and the first diff reported every file on the machine as new. That reads as
  a dramatic result and measures nothing. The rig now logs *N files in, N read back* and says loudly when the
  two disagree.
- **A window started within 200 seconds of the last input never gets the foreground** (measured 2026-10-22,
  #1340). That is Windows' `ForegroundLockTimeout`, which is 200000 ms by default. A probe that drives itself with
  `SendKeys` then types into whatever had the foreground, so it gets **nothing, and no error**. Its log shows
  every step and none of the events the keys should have raised. The probe's own `AppActivate` doesn't help, and
  neither does WScript.Shell's from the agent, since the agent has no window of its own and can't hand over a
  foreground it doesn't hold. A batch of probes run back to back shows it plainly: the first works, and the rest,
  each started within 200 s of the one before, log nothing. `SystemParametersInfo(SPI_SETFOREGROUNDLOCKTIMEOUT)`
  fails for the same reason. So the value is set in the account's registry instead, which takes effect at the
  next sign-in:

  ```powershell
  Set-ItemProperty 'HKCU:\Control Panel\Desktop' -Name ForegroundLockTimeout -Value 0 -Type DWord
  ```

  It was set on 2026-10-22, from an `exec:` action in the console session. Until the guest has signed in again,
  leave 200 s without input before each probe that sends keys.

Two details of the scheduled-task route are kept, because they cost a run each and the route is still worth
having for a genuine one-shot: the user must be domain-qualified (`COMPUTER\account`, backslash included) or
`schtasks /run` fails with `ERROR: Element not found.`, which names nothing; and `/it` needs **no** `/rp` —
passing a password alongside it is what produced that error. Keeping the password off the command line is
what this file tells you to do everywhere else anyway.

The guest is a disposable, isolated oracle VM; autologon on a machine that is not is a different decision.

### The scripted harness — `scripts/vb6-oracle.ps1`

Everything below this section is what the script automates. **Prefer the script**; keep reading only if you
need to do something it does not cover, or to understand why it does what it does.

```powershell
.\scripts\vb6-oracle.ps1 'CByte(100) + CByte(100)', 'CByte(200) + CByte(100)', '5 / 2'

Expression              Value Type    Err
----------              ----- ----    ---
CByte(100) + CByte(100) 200   Byte
CByte(200) + CByte(100)                 6
5 / 2                   2.5   Double
```

You give it expressions; it compiles them into a `Sub Main`, runs the real `vb6.exe`, and reports
`value | TypeName` — or `ERR<n>` where VB6 raised. `-Path probes.txt` reads one expression per line
(`'` comments and blanks skipped, `label: expression` to name a row). Objects come back on the pipeline,
so `| Format-Table`, `| Export-Csv`, `| Where-Object Err` all work.

**Two ways to reach VB6.** `-Local` uses an install on this machine. With no switch it opens a
**PowerShell Direct** session to a Hyper-V guest (`-VMName`, default `Win10`) — which is how the
maintainers run it, since VB6 is a 1998 Windows-only installer that few people want on their daily
driver. PowerShell Direct runs over the VMBus, so the guest needs **no network at all** — an isolated
switch with no IP route is fine.

Guest side, once:

```powershell
# in the guest, as an existing admin
$pw = Read-Host "password" -AsSecureString
New-LocalUser -Name hexoracle -Password $pw -PasswordNeverExpires
Add-LocalGroupMember -Group Administrators -Member hexoracle   # PowerShell Direct admits admins only
```

Host side, once:

```powershell
New-Item -ItemType Directory -Force "$env:USERPROFILE\.hexide" | Out-Null
Get-Credential | Export-Clixml "$env:USERPROFILE\.hexide\win10.cred"
```

`Export-Clixml` encrypts under DPAPI, so the file is readable only by that Windows account on that
machine — the password never lands in a script, a command line or a shell history. Override the location
with `-CredentialPath`.

**Getting the corpus out of the guest.** The round-trip tests need VB6's `VB98\Template` tree, and
`Copy-VMFile` only goes host→guest. Pull it the other way through the same session:

```powershell
$s = New-PSSession -VMName Win10 -Credential (Import-Clixml "$env:USERPROFILE\.hexide\win10.cred")
Copy-Item -FromSession $s -Recurse `
  -Path 'C:\Program Files (x86)\Microsoft Visual Studio\VB98\Template' `
  -Destination "$env:USERPROFILE\.hexide\vb6-template"
Remove-PSSession $s
```

Then set `HEXIDE_ROUNDTRIP_CORPUS` to that path. **This matters more than it looks:** without it
`SerializationCorpusTests` falls back to `demo/`, whose files are HexIDE-authored and filtered out by
`IsHexIdeAuthored`, so the gate passes **vacuously** — a serialization regression goes green. The corpus
is Microsoft's redistributable-restricted content and must stay out of the repository.

> **Sanity-check the harness before trusting a new answer.** Run a handful of rows that are already in
> the tables below — `CByte(100) + CByte(100)` → `200 | Byte` and `CByte(200) + CByte(100)` → `ERR6` are
> a good pair, because the second proves `Byte + Byte` really does stay `Byte`. If those reproduce, the
> loop is sound and a surprising new result is VB6 being surprising rather than the harness lying.

### Harness (reusable recipe) — the manual version

What `vb6-oracle.ps1` does internally, kept because the reasons are worth knowing when a probe misbehaves.

Two lessons learned the hard way:

1. **Use absolute paths + `CreateNoWindow`.** A relative `.vbp` path (or launching via a shell) makes `VB6.EXE`
   pop its GUI instead of doing a headless `/make`. Drive it through `System.Diagnostics.ProcessStartInfo`
   with `UseShellExecute=false`, `CreateNoWindow=true`, and an **absolute** `.vbp` path + `/out <errlog>`.
2. **Wrap every probe in `On Error Resume Next`.** A runtime error inside the probe (e.g. an overflow) pops a
   **modal error dialog on the user's screen** and blocks the run until it's dismissed. Capture `Err.Number`
   per case instead, so overflow is *data* (`ERR6`), not a modal. (This is exactly how the `Byte+Byte`
   overflow was found — the first, un-guarded probe hung on a `Runtime Error 6` modal.)
3. **The writer sub needs its own guard, and must print on every path.** `On Error Resume Next` is
   **per-procedure**, so `Main`'s guard does not extend into the helper that formats the row. `CStr(Null)`
   raises 94 and `CStr(<object>)` raises 438 — both perfectly good probe results — and an unguarded helper
   simply returns without printing. The case then **vanishes from the output**, which reads like a case you
   never ran rather than one that went wrong. Test `Null + 1` against any new harness: it should come back
   `Null | Null`, not disappear. Count the rows you get against the cases you sent.

`Module1.bas` shape:

```vb
Attribute VB_Name = "Module1"
Sub WT(f As Integer, label As String, v As Variant, en As Long)
    If en <> 0 Then Print #f, label & "=ERR" & en Else Print #f, label & "=" & v & "|" & TypeName(v)
End Sub
Sub Main()
    Dim f As Integer, v As Variant
    f = FreeFile
    Open "C:\...\out.txt" For Output As #f
    On Error Resume Next
    Err.Clear: v = 5.5 Mod 2: WT f, "mod", v, Err.Number   ' one line per case
    Close #f
End Sub
```

`verify.vbp` shape: `Type=Exe`, `Module=Module1; Module1.bas`, `Startup="Sub Main"`, `ExeName32="verify.exe"`.

Driver (PowerShell): start `VB6.EXE /make "<abs>\verify.vbp" /out "<abs>\err.log"` with `CreateNoWindow`, wait +
kill-on-timeout, then `Start-Process verify.exe -WindowStyle Hidden -PassThru -Wait`, then read `out.txt`.

**Probes that use a class (`Class_Initialize`/`Terminate`, objects) — three gotchas** (learned building the
Phase-4.2 refcount oracle):
1. The `.vbp` **must** carry the OLE Automation reference line, or the compiler reports *"User-defined type not
   defined"* for your own class: `Reference=*\G{00020430-0000-0000-C000-000000000046}#2.0#0##OLE Automation`.
   Copy a known-good `.vbp`/`.cls` header from `demo/*/` rather than hand-authoring the class-header bytes.
2. VB6 needs **CRLF + ASCII** source. The `Write` tool emits LF; convert before `/make`
   (`($c -replace "\`r\`n","\`n") -replace "\`n","\`r\`n"` then `WriteAllText(..., ASCII)`), or the module fails to
   load (same misleading *"User-defined type not defined"*).
   *Narrowed 2026-10-22 (#1020):* this holds for a class and a form, whose designer block must be CRLF. A `.bas` with
   lone-LF or lone-CR line ends loads and runs; see "A lone CR or LF in VB6 source".
3. Launching `vb6.exe` trips the shell sandbox — run the make/run PowerShell with `dangerouslyDisableSandbox:
   true` (it only writes to the scratch dir; this is the authorized dev-time toolchain). Avoid `Remove-Item` near
   the `C:\Program Files (x86)\…` path in the same command — the path-guard blocks it; let `/make` overwrite and
   `For Output` truncate instead.

**A form or display probe runs on the console session, and logs its session id.** A program started through
PowerShell Direct, or by `scripts/vb6-oracle.ps1`'s default route, runs in session 0, which displays no form: `Visible`
reads False after `Show`, and nothing takes focus or comes to the front. That is fine for an expression. It is wrong for
any row that reads a form's, a control's or the screen's state, and three such rows were wrong for that reason
(#4768). Run those through the console agent instead, and write the session id into the probe's log, so a reader can
see where each row was measured. The console is session 1 on the oracle guest:

```vb
Private Declare Function GetCurrentProcessId Lib "kernel32" () As Long
Private Declare Function ProcessIdToSessionId Lib "kernel32" (ByVal dwProcessId As Long, pSessionId As Long) As Long

Public Function SessionId() As Long
    Dim s As Long
    If ProcessIdToSessionId(GetCurrentProcessId(), s) <> 0 Then SessionId = s Else SessionId = -1
End Function
```

Measured 2026-11-18: the same build logged 1 run through the console agent and 0 run through PowerShell Direct.

---

## Extending the oracle (future phases)

Phase 3 (intrinsics) and beyond should verify, at minimum:
- Conversions: `CInt`/`CLng`/`CByte`/`CCur`/`CDec`/`CDbl`/`CSng`/`CDate` — rounding, ranges, overflow codes.
- `Rnd`/`Randomize` — the exact 24-bit LCG seed + first outputs (pin constants only after oracle confirmation).
- `Format`/`Format$` — the date/number/currency mask mini-language.
- Date library: `DateAdd`/`DateDiff`/`DatePart`/`Year`/`Month`/`Weekday`/`Now`, and how they treat the epoch.
- String funcs edge cases (`InStr` start arg, `Mid` boundaries, `Val` parsing).

Reuse the `On Error Resume Next` + `TypeName` harness above; keep the probe `.bas`/`.vbp` under a scratch dir,
never in the tree.

---


## Recording a measurement

Record the probe, value, type and error, along with the compiler/runtime versions, date and provenance.
Keep overturned conclusions and surprising rows; record what resisted explanation and what remains
unmeasured. Never replace a measured oddity with an inferred rule.

Build both native code and p-code wherever their answers could differ. HexIDE follows p-code, the
build the VB6 IDE runs; a native-only row remains provisional until p-code has answered too. See
[the two build modes and their probes](resume-next-into-a-block.md#a-new-axis-native-code-and-p-code)
and [native compiler switches](the-native-builds-hidden-switches-and-where-vb6exe-finds-c2-and-link.md).
Add new findings to the subject file, and add a subject to the index when needed.

### Before you write a page

On 26 December 2026, 103 open pull requests with new pages were read against each other and against this folder. Thirty-three couldn't merge as they stood. Twenty-one contradicted
something, in seventeen questions, and VB6 was asked all of them again. **In eight of the seventeen both sides were right, each under a condition that neither had named.** This folder was right
against the new page in five, and had to change in two. In the last two, two open pages disagreed and one of them was mistaken. Seven of the pages were there twice. These rules come from that.

**1. Look for the page that's there already.** Search this folder for the statement, the property and the error number, not only for your title. Search the open pull requests too:
`gh pr list --state open --search "<the word>"`. If there's a page, add a section to it. Two pages on one question will answer it differently one day.

**2. Name the condition your rule holds under.** These are the ones that decided the eight. If you didn't vary one that could matter, say so under *Not measured*:

| Condition | An example where it decides |
|---|---|
| native code or p-code | `x = n + Bump(n)`: p-code takes the old `n`, native code the new one |
| early or late bound | `ReadProperty(Null)` is 94 through `As PropertyBag` and 13 through `As Object` |
| the type of each value: whole, floating, Currency, String, Variant | `a(F1) = F2` as p-code calls `F2` first, but not where the two are Doubles |
| where the result goes | `Year(Null)` is Null in a Variant and error 94 in a Long |
| how large the number is | `CLng("&H…")` past 32 bits is 6 up to 44 bits, and 13 from 45 on |
| the size saved in the file | a Toolbar with captions at `Align` 0, saved 660 high, stays 660. Every other height is fitted to its buttons |
| what was open or had run before | saving a form that loaded with errors asks for a name, but not if only its code window has been opened |
| ByVal or ByRef, and the parameter's type | an object let go in a listener ends after the handler with `As K1`, and at the `Set` with `As Object` |

**3. Give each row a fresh start.** Load the form again, or run the program again, before each key and each assignment. A probe that pressed Tab and then Shift+Tab on one form measured the second key on a form
that the first had changed, and four of its rows were wrong.

**4. Read `Err` and the value, both.** "Nothing happened" can be an error under `On Error Resume Next`. This folder said for two months that an MSFlexGrid ignores a setting out of range. It raises 380.

**5. Write the rule no wider than its rows.** "Whatever its type" needs a row for each type, and "in every case" one for each case. [The marker below](#a-rule-names-the-row-that-tells-it-apart) is for this: if you can't name the row that
rules out the nearest other rule, ask VB6 for that row now, while the probe is there.

**6. When a measurement contradicts this folder, don't pick a side.** Find out first how the older one was asked: early or late bound, which build, which types, what ran before it. Then ask one program both ways, with
the row that tells the two apart.
- **If both hold,** write the condition into both places, in the same pull request.
- **If the older one is wrong,** correct its sentence there, with the date, and keep what it said: "asked again on ...: this said ...". Don't delete its row. The next reader will have the same guess.
- **If you can't tell,** say so in both, and leave the older sentence standing.

**7. Say what it settles.** Search for "Not measured", "unmeasured" and "left open" on the page and its neighbours, and point from there to your section. If `docs/MISSING_LANGUAGE.md` says that something is unmeasured, and now it isn't,
change that row as well.

**8. Put a line in the [subject index](#subject-index),** beside the others of its page. Thirty of the 103 had none, and nothing in the build tells you. If the page is new, link it from the page a reader would look at first.

### A rule names the row that tells it apart

A sentence that states a rule beyond its rows, with words such as "always", "never", "every", "any", "whatever"
or "for the same reason", names the row where that rule parts from its nearest rival, and the rival it rules out:

`(discriminating: <row>; rules out <rival rule>)`

- **`<row>`** is the row's first cell exactly as its table writes it: an ID such as `R2`, or the probe in
  backticks. Separate several with commas.
- **The rival rule** is the reading a careful reader could otherwise take from the same rows. Naming it is what
  the marker is for: a row can exist and still fit both readings, as #4241's only nested row did.

Two other answers need no row:

- **`(scope: the rows above)`:** the sentence describes only the measured rows and generalises nothing.
  Rewording it so it plainly says that is often better.
- **`(no rule fits)`:** measured, with no rule we would defend, as above. A sentence may say "never" about what
  was seen without being pushed into inventing a rule.

#5652's check reads prose, not table lines. It confirms that each named row is the first cell of a row on the
same page, and lists a generalising sentence with no marker in its paragraph. Whether the row really tells the
two rules apart is the reviewer's call. Existing pages aren't swept; the marker applies to new and edited text.

This in-tree split prepares the move decided in #1216: `hexide-io/vb6-behaviour`, with measurements
under CC BY 4.0 and probe code under MIT. The neutral repository will be created after this split lands.

The migration audit is `python3 scripts/check-oracle-split.py` from the repository root. It compares
all table rows verbatim and checks the original prose and probes against the pinned pre-split revision;
an optional revision argument selects another baseline. This audits the split, rather than new measurements
added afterwards.

## Subject index

- [Verified findings](verified-findings.md#verified-findings)
- [`Abs` at a type's minimum (2026-12-22, `/make`, native and p-code, SP6)](verified-findings.md#abs-at-a-types-minimum-2026-12-22-make-native-and-p-code-sp6)
- [Negative counts, a start before 1, and `Date$` (2026-12-22, `/make`, native and p-code, SP6)](verified-findings.md#negative-counts-a-start-before-1-and-date-2026-12-22-make-native-and-p-code-sp6)
- [The first day of the week under three regional settings, and arguments past an Integer (2026-12-22, #7846, `/make`, native and p-code, SP6)](verified-findings.md#the-first-day-of-the-week-under-three-regional-settings-and-arguments-past-an-integer-2026-12-22-7846-make-native-and-p-code-sp6)
- [The week of the year, for every first day and first week (2026-12-22, `/make`, native and p-code, SP6)](verified-findings.md#the-week-of-the-year-for-every-first-day-and-first-week-2026-12-22-make-native-and-p-code-sp6)
- [Assumptions overturned by the oracle](assumptions-overturned-by-the-oracle.md#assumptions-overturned-by-the-oracle)
- [`Class_Terminate` lifecycle (interpreter-advanced Phase 4.2)](class_terminate-lifecycle.md#class_terminate-lifecycle-interpreter-advanced-phase-42)
- [An argument two listeners share, and a control of another form in a `WithEvents` variable (2026-12-25, #8018, `/make`, native and p-code, SP6)](what-two-listeners-share-and-another-forms-control-in-a-withevents-variable.md#an-argument-two-listeners-share-and-a-control-of-another-form-in-a-withevents-variable-2026-12-25-8018-make-native-and-p-code-sp6)
- [Custom events — `Event` / `RaiseEvent` / `WithEvents` (interpreter-advanced Phase 5)](custom-events--event--raiseevent--withevents.md#custom-events--event--raiseevent--withevents-interpreter-advanced-phase-5)
- [Connecting from outside the class, and what a listener hears as it goes (2026-12-23, #8018, `/make`, native and p-code, SP6)](custom-events--event--raiseevent--withevents.md#connecting-from-outside-the-class-and-what-a-listener-hears-as-it-goes-2026-12-23-8018-make-native-and-p-code-sp6)
- [What the listeners share, and connecting during the event (2026-12-24, #8018, `/make`, native and p-code, SP6)](custom-events--event--raiseevent--withevents.md#what-the-listeners-share-and-connecting-during-the-event-2026-12-24-8018-make-native-and-p-code-sp6)
- [A form heard through `WithEvents` (2026-12-24, #8368, `/make`, native and p-code, SP6)](custom-events--event--raiseevent--withevents.md#a-form-heard-through-withevents-2026-12-24-8368-make-native-and-p-code-sp6)
- [`End` fires no `Class_Terminate` (interpreter-debugger reset)](end-fires-no-class_terminate.md#end-fires-no-class_terminate-interpreter-debugger-reset)
- [When a Sub Main program returns: the order objects terminate in (2026-11-16, #1490)](end-fires-no-class_terminate.md#when-a-sub-main-program-returns-the-order-objects-terminate-in-2026-11-16-1490)
- [Closing the IDE with a program running ends the program as `End` does (2026-12-12, #5665)](end-fires-no-class_terminate.md#closing-the-ide-with-a-program-running-ends-the-program-as-end-does-2026-12-12-5665)
- [A program that starts with a form, and an undeclared local (2026-12-23, #8017, #8014, `/make`, native and p-code, SP6)](end-fires-no-class_terminate.md#a-program-that-starts-with-a-form-and-an-undeclared-local-2026-12-23-8017-8014-make-native-and-p-code-sp6)
- [Relational comparison + `ChDir`/`ChDrive` (2026-08-03 gap-audit fixes)](relational-comparison--chdirchdrive.md#relational-comparison--chdirchdrive-2026-08-03-gap-audit-fixes)
- [ChDrive, ChDir and CurDir on two drives (2026-12-07, #6424, `/make`, native and p-code, SP6)](chdrive-chdir-and-curdir-on-two-drives.md#chdrive-chdir-and-curdir-on-two-drives-2026-12-07-6424-make-native-and-p-code-sp6)
- [Control arrays (2026-08-10)](control-arrays.md#control-arrays-2026-08-10)
- [Event procedures for an array element, in VB6's IDE (2026-11-16, #4205)](control-arrays.md#event-procedures-for-an-array-element-in-vb6s-ide-2026-11-16-4205)
- [When F5 checks an event procedure's declaration: an empty one isn't, and a menu's Click is (2026-12-03, #6284, IDE, SP6)](control-arrays.md#when-f5-checks-an-event-procedures-declaration-an-empty-one-isnt-and-a-menus-click-is-2026-12-03-6284-ide-sp6)
- [What counts as an empty procedure for F5's declaration check (2026-12-04, #6318, IDE, SP6)](control-arrays.md#what-counts-as-an-empty-procedure-for-f5s-declaration-check-2026-12-04-6318-ide-sp6)
- [For Each over a control array (2026-11-18, #4716)](control-arrays.md#for-each-over-a-control-array-2026-11-18-4716)
- [Which run-time values Load copies (2026-11-21, #807, SP6)](control-arrays.md#which-run-time-values-load-copies-2026-11-21-807-sp6)
- [`.Item` on a control array (2026-12-12, #6815, `/make`, native and p-code, SP6)](control-arrays.md#item-on-a-control-array-2026-12-12-6815-make-native-and-p-code-sp6)
- [`Load` and `Unload` of an element named through a form or a variable (2026-12-22, #7852, `/make`, native and p-code, SP6)](control-arrays.md#load-and-unload-of-an-element-named-through-a-form-or-a-variable-2026-12-22-7852-make-native-and-p-code-sp6)
- [`Load` of an element as a form's first use of a control (2026-12-30, #9276, `/make`, native and p-code, SP6)](control-arrays.md#load-of-an-element-as-a-forms-first-use-of-a-control-2026-12-30-9276-make-native-and-p-code-sp6)
- [A loaded element's TabIndex, and the order For Each gives (2026-12-22, #7954 and #8004, `/make`, native and p-code, SP6)](control-arrays.md#a-loaded-elements-tabindex-and-the-order-for-each-gives-2026-12-22-7954-and-8004-make-native-and-p-code-sp6)
- [`Set x.Container = y` moves a control: its place, its unit, its order and its focus (2026-12-22, #7857, `/make`, native and p-code, SP6)](a-controls-container-set-at-run-time.md#set-xcontainer--y-moves-a-control-its-place-its-unit-its-order-and-its-focus-2026-12-22-7857-make-native-and-p-code-sp6)
- [Which handlers run once a control has moved, and what the page above left open (2026-12-25, #8181, #7857, `/make`, native and p-code, SP6)](a-controls-container-set-at-run-time.md#which-handlers-run-once-a-control-has-moved-and-what-the-page-above-left-open-2026-12-25-8181-7857-make-native-and-p-code-sp6)
- [What a control looks like when its container or its form is disabled (2026-12-25, #7788, `/make`, native and p-code, SP6)](what-a-control-looks-like-when-its-container-is-disabled.md#what-a-control-looks-like-when-its-container-or-its-form-is-disabled-2026-12-25-7788-make-native-and-p-code-sp6)
- [Option buttons — `Value` is a Boolean, and the group can be empty (2026-08-22, #95)](option-buttons--value-is-a-boolean-and-the-group-can-be-empty.md#option-buttons--value-is-a-boolean-and-the-group-can-be-empty-2026-08-22-95)
- [Two controls of one name (2026-10-12, #854)](two-controls-of-one-name.md#two-controls-of-one-name-2026-10-12-854)
- [A form-based game's runtime surface (2026-10-12)](a-form-based-games-runtime-surface.md#a-form-based-games-runtime-surface-2026-10-12)
- [A form as an object: its names, its lifecycle and its predeclared instance (2026-10-14, #822)](a-form-as-an-object-its-names-its-lifecycle-and-its-predeclared-instance.md#a-form-as-an-object-its-names-its-lifecycle-and-its-predeclared-instance-2026-10-14-822)
- [A form that goes while its variable holds one of its own controls (2026-12-24, #8378, `/make`, native and p-code, SP6)](a-form-as-an-object-its-names-its-lifecycle-and-its-predeclared-instance.md#a-form-that-goes-while-its-variable-holds-one-of-its-own-controls-2026-12-24-8378-make-native-and-p-code-sp6)
- [A variable that holds a control of an unloaded form (2026-12-29, #9237, #8391, `/make`, native and p-code, SP6)](a-form-as-an-object-its-names-its-lifecycle-and-its-predeclared-instance.md#a-variable-that-holds-a-control-of-an-unloaded-form-2026-12-29-9237-8391-make-native-and-p-code-sp6)
- [`Load` and `Unload` given what isn't a form (2026-12-29, `/make`, native and p-code, SP6)](a-form-as-an-object-its-names-its-lifecycle-and-its-predeclared-instance.md#load-and-unload-given-what-isnt-a-form-2026-12-29-make-native-and-p-code-sp6)
- [Assigning to a control property (2026-10-12, #768)](assigning-to-a-control-property.md#assigning-to-a-control-property-2026-10-12-768)
- [What a palette colour paints as (2026-11-21, #786, SP6)](assigning-to-a-control-property.md#what-a-palette-colour-paints-as-2026-11-21-786-sp6)
- [Reading `Tag` back: a typed String early-bound, a Variant late-bound (2026-12-21, #7539, SP6)](assigning-to-a-control-property.md#reading-tag-back-a-typed-string-early-bound-a-variant-late-bound-2026-12-21-7539-sp6)
- [A form's own saved `Tag` (2026-12-21, #7551, SP6)](assigning-to-a-control-property.md#a-forms-own-saved-tag-2026-12-21-7551-sp6)
- [Which reads are early-bound, empty and non-numeric Strings, and a class's members (2026-12-21, #7539, SP6)](assigning-to-a-control-property.md#which-reads-are-early-bound-empty-and-non-numeric-strings-and-a-classs-members-2026-12-21-7539-sp6)
- [Fields, array elements, `CallByName`, and other String getters (2026-12-21, #7539, SP6)](assigning-to-a-control-property.md#fields-array-elements-callbyname-and-other-string-getters-2026-12-21-7539-sp6)
- [Slots of any class, `Controls` lookups, `As Form`, parameters and results (2026-12-21, #7539, SP6)](assigning-to-a-control-property.md#slots-of-any-class-controls-lookups-as-form-parameters-and-results-2026-12-21-7539-sp6)
- [A numeric or Boolean `Tag` through every slot, and whole arrays of objects through a Variant (2026-12-21, #7539, SP6)](assigning-to-a-control-property.md#a-numeric-or-boolean-tag-through-every-slot-and-whole-arrays-of-objects-through-a-variant-2026-12-21-7539-sp6)
- [Every way a slot is declared, as a specific class and as `Control`, `Form`, `Object` and `Variant` (2026-12-22, #7539, SP6)](assigning-to-a-control-property.md#every-way-a-slot-is-declared-as-a-specific-class-and-as-control-form-object-and-variant-2026-12-22-7539-sp6)
- [A Type's `As New` field passed on, a project-qualified class, a bang lookup through a parameter, a form's own Label member, and a class named like a control (2026-12-22, #7539, SP6)](assigning-to-a-control-property.md#a-types-as-new-field-passed-on-a-project-qualified-class-a-bang-lookup-through-a-parameter-a-forms-own-label-member-and-a-class-named-like-a-control-2026-12-22-7539-sp6)
- [A bang on a held `Controls` collection, `CallByName` with 3, and a project class named `Control` (2026-12-22, #7539, SP6)](assigning-to-a-control-property.md#a-bang-on-a-held-controls-collection-callbyname-with-3-and-a-project-class-named-control-2026-12-22-7539-sp6)
- [A control reached through a form and `!` (2026-12-23, #8075, #8210, `/make`, native and p-code, SP6)](a-control-reached-through-a-form-and-a-bang.md#a-control-reached-through-a-form-and--2026-12-23-8075-8210-make-native-and-p-code-sp6)
- [`Me("Text1")`, a form's default member (2026-12-26, #9027, #9026, `/make`, native and p-code, SP6)](a-forms-controls-collection-and-typeof-on-a-control.md#metext1-a-forms-default-member-2026-12-26-9027-9026-make-native-and-p-code-sp6)
- [A control array, two bangs in a row, and an argument that starts with a dot (2026-12-25, #8529, `/make`, native and p-code, SP6)](a-control-reached-through-a-form-and-a-bang.md#a-control-array-two-bangs-in-a-row-and-an-argument-that-starts-with-a-dot-2026-12-25-8529-make-native-and-p-code-sp6)
- [A parameter typed by project-qualified class reads the class's own member (2026-12-22, #7697, `/make`, native and p-code, SP6)](assigning-to-a-control-property.md#a-parameter-typed-by-project-qualified-class-reads-the-classs-own-member-2026-12-22-7697-make-native-and-p-code-sp6)
- [What an array of objects is called (2026-12-22, #7633, `/make`, native and p-code, and IDE, SP6)](assigning-to-a-control-property.md#what-an-array-of-objects-is-called-2026-12-22-7633-make-native-and-p-code-and-ide-sp6)
- [A list's members: ListCount, List(i), AddItem's index and RemoveItem (2026-10-22, #821)](a-lists-members-listcount-list.md#a-lists-members-listcount-listi-additems-index-and-removeitem-2026-10-22-821)
- [The order a Sorted ListBox or ComboBox keeps (2026-11-20, #5059, SP6)](the-order-a-sorted-listbox-or-combobox-keeps.md#the-order-a-sorted-listbox-or-combobox-keeps-2026-11-20-5059-sp6)
- [A list's NewIndex and ItemData, and the List and ItemData records a form saves (2026-11-20, #5106, #5114, SP6)](a-lists-newindex-itemdata-and-saved-records.md#a-lists-newindex-and-itemdata-and-the-list-and-itemdata-records-a-form-saves-2026-11-20-5106-5114-sp6)
- [List and ItemData records that disagree, run short or long, or hold odd text (2026-11-20, #5127, SP6)](a-lists-newindex-itemdata-and-saved-records.md#records-that-disagree-run-short-or-long-or-hold-odd-text-2026-11-20-5127-sp6)
- [Signs and whitespace before an ItemData entry's digits (2026-11-20, #5127, SP6)](a-lists-newindex-itemdata-and-saved-records.md#signs-and-whitespace-before-an-itemdata-entrys-digits-2026-11-20-5127-sp6)
- [A vertical tab or form feed before an ItemData entry, and whitespace before its sign (2026-12-02, #5127, SP6)](a-lists-newindex-itemdata-and-saved-records.md#a-vertical-tab-or-form-feed-before-an-itemdata-entry-and-whitespace-before-its-sign-2026-12-02-5127-sp6)
- [A List record cut short, opened in VB6's IDE (2026-11-22, #5147, IDE, SP6)](a-lists-newindex-itemdata-and-saved-records.md#a-list-record-cut-short-opened-in-vb6s-ide-2026-11-22-5147-ide-sp6)
- [A list's saved items in VB6's designer, and the order and ItemData they load with (2026-11-20, #5121, SP6)](a-lists-saved-items-in-the-designer-and-at-load.md#a-lists-saved-items-in-vb6s-designer-and-the-order-and-itemdata-they-load-with-2026-11-20-5121-sp6)
- [A Columns ListBox in VB6's designer and in a run (2026-11-21, #5133, SP6)](a-lists-saved-items-in-the-designer-and-at-load.md#a-columns-listbox-in-vb6s-designer-and-in-a-run-2026-11-21-5133-sp6)
- [A ListBox's loaded Height, in whole rows (2026-12-07, #6227, IDE, SP6)](a-listboxs-loaded-height-in-whole-rows.md#a-listboxs-loaded-height-in-whole-rows-2026-12-07-6227-ide-sp6)
- [A fractional size line, and a readable line followed by a refused one (2026-12-22, #6665, `/make` and IDE, SP6)](a-listboxs-loaded-height-in-whole-rows.md#a-fractional-size-line-and-a-readable-line-followed-by-a-refused-one-2026-12-22-6665-make-and-ide-sp6)
- [A fractional `Height` on the other ListBox shapes (2026-12-22, #7707, `/make` and IDE, SP6)](a-listboxs-loaded-height-in-whole-rows.md#a-fractional-height-on-the-other-listbox-shapes-2026-12-22-7707-make-and-ide-sp6)
- [A ListBox's Height set in code (2026-12-25, #8897 and #7864, `/make`, native and p-code, SP6)](a-listboxs-loaded-height-in-whole-rows.md#a-listboxs-height-set-in-code-2026-12-25-8897-and-7864-make-native-and-p-code-sp6)
- [A checkbox ListBox's row height, and a list loaded under one row (2026-12-08, #6493, IDE, SP6)](a-checkbox-listboxs-row-height.md#a-checkbox-listboxs-row-height-and-a-list-loaded-under-one-row-2026-12-08-6493-ide-sp6)
- [VB6's own Mover ListBox template loads its lists at whole rows (2026-12-08, #6551, IDE, SP6)](vb6s-mover-listbox-template-loads-at-whole-rows.md#vb6s-own-mover-listbox-template-loads-its-lists-at-whole-rows-2026-12-08-6551-ide-sp6)
- [A ComboBox's Text, at each Style, from code (2026-10-22, #926)](a-comboboxs-text-at-each-style-from-code.md#a-comboboxs-text-at-each-style-from-code-2026-10-22-926)
- [A ComboBox's Clear, at each Style (2026-12-23, #7931, `/make`, native and p-code, SP6)](a-comboboxs-text-at-each-style-from-code.md#a-comboboxs-clear-at-each-style-2026-12-23-7931-make-native-and-p-code-sp6)
- [A ComboBox's Click, Change and DropDown, with real input (2026-10-22, #1429)](a-comboboxs-click-change-and-dropdown-with-real-input.md#a-comboboxs-click-change-and-dropdown-with-real-input-2026-10-22-1429)
- [Picking from the open list, and what the ComboBox is on (2026-12-25, #8472, `/make`, native code, SP6)](a-comboboxs-click-change-and-dropdown-with-real-input.md#picking-from-the-open-list-and-what-the-combobox-is-on-2026-12-25-8472-make-native-code-sp6)
- [A Simple Combo's list, drawn and clicked (2026-10-23, #1603)](a-simple-combos-list-drawn-and-clicked.md#a-simple-combos-list-drawn-and-clicked-2026-10-23-1603)
- [A Simple Combo's Height, by font, at load and from code (2026-11-21, #1655, `/make`, SP6)](a-simple-combos-height-by-font.md#a-simple-combos-height-by-font-at-load-and-from-code-2026-11-21-1655-make-sp6)
- [Out of stack space — Error 28 (2026-08-22, #80)](out-of-stack-space--error-28.md#out-of-stack-space--error-28-2026-08-22-80)
- [Infinity, NaN, and division by zero (2026-08-22)](infinity-nan-and-division-by-zero.md#infinity-nan-and-division-by-zero-2026-08-22)
- [A Variant 1 / 0 is 11, not 6 (2026-12-22, `/make`, native and p-code, SP6)](infinity-nan-and-division-by-zero.md#a-variant-1--0-is-11-not-6-2026-12-22-make-native-and-p-code-sp6)
- [Declared type, Variant subtype, and overflow promotion (2026-08-22)](declared-type-variant-subtype-and-overflow-promotion.md#declared-type-variant-subtype-and-overflow-promotion-2026-08-22)
- [A long String into a Currency, a hexadecimal one into an Integer, and Abs at the ends (2026-12-23, #7985, #7990, `/make`, native and p-code, SP6)](declared-type-variant-subtype-and-overflow-promotion.md#a-long-string-into-a-currency-a-hexadecimal-one-into-an-integer-and-abs-at-the-ends-2026-12-23-7985-7990-make-native-and-p-code-sp6)
- [More Strings into a Currency and an Integer (2026-12-23, #7985, `/make`, native and p-code, SP6)](declared-type-variant-subtype-and-overflow-promotion.md#more-strings-into-a-currency-and-an-integer-2026-12-23-7985-make-native-and-p-code-sp6)
- [The same Strings in a constant, a For and a Select Case (2026-12-23, #7985, `/make`, native and p-code, SP6)](declared-type-variant-subtype-and-overflow-promotion.md#the-same-strings-in-a-constant-a-for-and-a-select-case-2026-12-23-7985-make-native-and-p-code-sp6)
- [The `Empty` literal (2026-08-22, #126)](the-empty-literal.md#the-empty-literal-2026-08-22-126)
- [The `App` object — and the difference between F5 and a compiled exe (2026-09-01, #136)](the-app-object--and-the-difference-between-f5-and-a-compiled-exe.md#the-app-object--and-the-difference-between-f5-and-a-compiled-exe-2026-09-01-136)
- [A missing value in an expression is 13 (2026-12-23, SP6, native and p-code)](ismissing-and-the-shape-of-an-omitted-argument.md#a-missing-value-in-an-expression-is-13-2026-12-23-sp6-native-and-p-code)
- [`IsMissing`, and the shape of an omitted argument (2026-09-01)](ismissing-and-the-shape-of-an-omitted-argument.md#ismissing-and-the-shape-of-an-omitted-argument-2026-09-01)
- [An omitted argument declared as an object type (2026-12-23, #8198, `/make`, native and p-code, SP6)](ismissing-and-the-shape-of-an-omitted-argument.md#an-omitted-argument-declared-as-an-object-type-2026-12-23-8198-make-native-and-p-code-sp6)
- [An omitted Variant passed on to a typed parameter (2026-12-25, #8186, `/make`, native and p-code, SP6)](ismissing-and-the-shape-of-an-omitted-argument.md#an-omitted-variant-passed-on-to-a-typed-parameter-2026-12-25-8186-make-native-and-p-code-sp6)
- [A control VB6 cannot load renders as an empty box (2026-09-01, design-time)](a-control-vb6-cannot-load-renders-as-an-empty-box.md#a-control-vb6-cannot-load-renders-as-an-empty-box-2026-09-01-design-time)
- [A UserControl the project no longer has (2026-12-25, #6916, IDE, SP6)](a-control-vb6-cannot-load-renders-as-an-empty-box.md#a-usercontrol-the-project-no-longer-has-2026-12-25-6916-ide-sp6)
- [Bitwise And / Or / Xor / Not — the result-type ladder (2026-09-02, #166)](bitwise-and--or--xor--not--the-result-type-ladder.md#bitwise-and--or--xor--not--the-result-type-ladder-2026-09-02-166)
- [Null with And, Or and Xor: a rule that fits every row (2026-11-30, #5876, SP6)](bitwise-and--or--xor--not--the-result-type-ladder.md#null-with-and-or-and-xor-a-rule-that-fits-every-row-2026-11-30-5876-sp6)
- [A Date, or numeric text, as an operand of `And`, `Or`, `Xor` or `Not` (2026-11-30, #5914, SP6)](a-date-or-numeric-text-in-a-bitwise-operator.md#a-date-or-numeric-text-as-an-operand-of-and-or-xor-or-not-2026-11-30-5914-sp6)
- [DefType — default typing by first letter (2026-09-02, #169)](deftype--default-typing-by-first-letter.md#deftype--default-typing-by-first-letter-2026-09-02-169)
- [A DefObj variable is late-bound (2026-12-23, #7994, `/make`, native and p-code, SP6)](deftype--default-typing-by-first-letter.md#a-defobj-variable-is-late-bound-2026-12-23-7994-make-native-and-p-code-sp6)
- [A DefObj name with no Dim is late-bound too (2026-12-23, #7994, `/make`, native and p-code, SP6)](deftype--default-typing-by-first-letter.md#a-defobj-name-with-no-dim-is-late-bound-too-2026-12-23-7994-make-native-and-p-code-sp6)
- [Variant arithmetic promotes; a declared type is a ceiling (2026-09-02, #122)](variant-arithmetic-promotes-a-declared-type-is-a-ceiling.md#variant-arithmetic-promotes-a-declared-type-is-a-ceiling-2026-09-02-122)
- [Not, a numeric String and a Decimal with a Date (2026-12-23, #8130, `/make`, native and p-code, SP6)](variant-arithmetic-promotes-a-declared-type-is-a-ceiling.md#not-a-numeric-string-and-a-decimal-with-a-date-2026-12-23-8130-make-native-and-p-code-sp6)
- [Member chains, including module-qualified ones (2026-09-02, #173)](member-chains-including-module-qualified-ones.md#member-chains-including-module-qualified-ones-2026-09-02-173)
- [Chained writes: through a module qualifier, with Set, and through a member that returns a UDT (2026-11-14, #173)](chained-writes-qualified-set-and-udt-returning-members.md#chained-writes-through-a-module-qualifier-with-set-and-through-a-member-that-returns-a-udt-2026-11-14-173)
- [A qualified write through an object, and through another module's UDT property (2026-11-14, #3941)](chained-writes-qualified-set-and-udt-returning-members.md#a-qualified-write-through-an-object-and-through-another-modules-udt-property-2026-11-14-3941)
- [A Type field that holds an object (2026-11-14, #3924)](a-type-field-that-holds-an-object.md#a-type-field-that-holds-an-object-2026-11-14-3924)
- [Fields of other object types, and Set through an indexed Type, an array field or a Variant field (2026-11-20, #3924)](a-type-field-that-holds-an-object.md#fields-of-other-object-types-and-set-through-an-indexed-type-an-array-field-or-a-variant-field-2026-11-20-3924)
- [Fields of every other control class, and of a form (2026-12-22, #3924, `/make`, native and p-code, SP6)](a-type-field-that-holds-an-object.md#fields-of-every-other-control-class-and-of-a-form-2026-12-22-3924-make-native-and-p-code-sp6)
- [A variable declared As StdFont, Font or IFontDisp (2026-12-23, #8120, `/make`, native and p-code, SP6)](a-type-field-that-holds-an-object.md#a-variable-declared-as-stdfont-font-or-ifontdisp-2026-12-23-8120-make-native-and-p-code-sp6)
- [OLE_COLOR and OLE_HANDLE as a Type member's type (2026-12-12, #6817, `/make`, native and p-code, SP6)](ole-color-and-ole-handle-in-a-type.md#ole_color-and-ole_handle-as-a-type-members-type-2026-12-12-6817-make-native-and-p-code-sp6)
- [stdole's other types in a project with no references (2026-12-14, #6864, `/make`, native and p-code, SP6)](ole-color-and-ole-handle-in-a-type.md#stdoles-other-types-in-a-project-with-no-references-2026-12-14-6864-make-native-and-p-code-sp6)
- [stdole's other names without its reference, as a Type's field and as a variable (2026-12-22, #7583, `/make`, native and p-code, SP6)](ole-color-and-ole-handle-in-a-type.md#stdoles-other-names-without-its-reference-as-a-types-field-and-as-a-variable-2026-12-22-7583-make-native-and-p-code-sp6)
- [stdole's names in a parameter and a Function's result (2026-12-22, #7583, `/make`, native and p-code, and IDE, SP6)](ole-color-and-ole-handle-in-a-type.md#stdoles-names-in-a-parameter-and-a-functions-result-2026-12-22-7583-make-native-and-p-code-and-ide-sp6)
- [Each of the libraries' names as a parameter and as a result (2026-12-23, #7994, `/make`, native and p-code, SP6)](ole-color-and-ole-handle-in-a-type.md#each-of-the-libraries-names-as-a-parameter-and-as-a-result-2026-12-23-7994-make-native-and-p-code-sp6)
- [stdole's names with the reference, as a field and as a variable (2026-12-23, #7583, `/make`, native and p-code, SP6)](ole-color-and-ole-handle-in-a-type.md#stdoles-names-with-the-reference-as-a-field-and-as-a-variable-2026-12-23-7583-make-native-and-p-code-sp6)
- [Implements, and interface-typed variables (2026-09-02, #186)](implements-and-interface-typed-variables.md#implements-and-interface-typed-variables-2026-09-02-186)
- [An interface reference held in an Object, a Variant or a Collection (2026-12-22, #7865, `/make`, native and p-code, SP6)](implements-and-interface-typed-variables.md#an-interface-reference-held-in-an-object-a-variant-or-a-collection-2026-12-22-7865-make-native-and-p-code-sp6)
- [An interface in a field, an array, a parameter and a UserControl (2026-12-24, #7580, #7865, `/make`, native and p-code, SP6)](implements-and-interface-typed-variables.md#an-interface-in-a-field-an-array-a-parameter-and-a-usercontrol-2026-12-24-7580-7865-make-native-and-p-code-sp6)
- [A `ByRef` parameter As an interface, given a variable declared otherwise (2026-12-24, #8422, `/make`, native and p-code, SP6)](implements-and-interface-typed-variables.md#a-byref-parameter-as-an-interface-given-a-variable-declared-otherwise-2026-12-24-8422-make-native-and-p-code-sp6)
- [Static locals (2026-09-02)](static-locals.md#static-locals-2026-09-02)
- [Omitted optional arguments, and string operands to numeric intrinsics (2026-09-02)](omitted-optional-arguments-and-string-operands-to-numeric-intrinsics.md#omitted-optional-arguments-and-string-operands-to-numeric-intrinsics-2026-09-02)
- [Line continuations and statement separators (2026-09-02)](line-continuations-and-statement-separators.md#line-continuations-and-statement-separators-2026-09-02)
- [Five statement shapes VB6 compiles, from the corpus (2026-12-15, #7036, `/make`, native and p-code, SP6)](five-statement-shapes-vb6-compiles-from-the-corpus.md#five-statement-shapes-vb6-compiles-from-the-corpus-2026-12-15-7036-make-native-and-p-code-sp6)
- [Type characters on call statements, members as file numbers and For counters, and bang-key punctuation (2026-12-16, #7209, `/make`, native and p-code, SP6)](five-statement-shapes-vb6-compiles-from-the-corpus.md#type-characters-on-call-statements-members-as-file-numbers-and-for-counters-and-bang-key-punctuation-2026-12-16-7209-make-native-and-p-code-sp6)
- [A bang key holding `]`, a tab or a Windows-1252 letter (2026-12-22, #7252, `/make`, native and p-code, SP6)](five-statement-shapes-vb6-compiles-from-the-corpus.md#a-bang-key-holding--a-tab-or-a-windows-1252-letter-2026-12-22-7252-make-native-and-p-code-sp6)
- [A tab in source code becomes spaces, 8 wide (2026-12-22, #7687, `/make`, native and p-code, SP6)](a-tab-in-source-code.md#a-tab-in-source-code-becomes-spaces-8-wide-2026-12-22-7687-make-native-and-p-code-sp6)
- [In the IDE, in a comment, and on a save (2026-12-25, #7687, IDE, SP6)](a-tab-in-source-code.md#in-the-ide-in-a-comment-and-on-a-save-2026-12-25-7687-ide-sp6)
- [Enums (2026-09-03)](enums.md#enums-2026-09-03)
- [An Enum member whose bracketed name holds a dot (2026-11-28, #5833, SP6)](enums.md#an-enum-member-whose-bracketed-name-holds-a-dot-2026-11-28-5833-sp6)
- [What a bracketed Enum member holds, and what reading it gives (2026-11-30, #5833, SP6)](enums.md#what-a-bracketed-enum-member-holds-and-what-reading-it-gives-2026-11-30-5833-sp6)
- [An enum and Long passed ByRef: one type to the compiler (2026-12-07, #6378, `/make`, native and p-code, SP6)](enums.md#an-enum-and-long-passed-byref-one-type-to-the-compiler-2026-12-07-6378-make-native-and-p-code-sp6)
- [An array declared with an enum type is a Long array (2026-12-07, #6400, `/make`, native and p-code, SP6)](enums.md#an-array-declared-with-an-enum-type-is-a-long-array-2026-12-07-6400-make-native-and-p-code-sp6)
- [Two modules' Private Enums, library Enums as parameters, and what a bare name reads (2026-12-23, #7981, #7994, #8011, `/make`, native and p-code, SP6)](enums.md#two-modules-private-enums-library-enums-as-parameters-and-what-a-bare-name-reads-2026-12-23-7981-7994-8011-make-native-and-p-code-sp6)
- [The member after the largest Long, and a few programs VB6 won't compile (2026-12-23, #8033, `/make`, native and p-code, SP6)](enums.md#the-member-after-the-largest-long-and-a-few-programs-vb6-wont-compile-2026-12-23-8033-make-native-and-p-code-sp6)
- [A Function's result declared as an Enum, and names a procedure shares with one (2026-12-23, #7927, #8011, `/make`, native and p-code, SP6)](enums.md#a-functions-result-declared-as-an-enum-and-names-a-procedure-shares-with-one-2026-12-23-7927-8011-make-native-and-p-code-sp6)
- [An Enum behind the project's name, and another module's Private one (2026-12-23, #7927, #7981, `/make`, native and p-code, SP6)](enums.md#an-enum-behind-the-projects-name-and-another-modules-private-one-2026-12-23-7927-7981-make-native-and-p-code-sp6)
- [ReDim with an enum type: the enum's own name, not Long (2026-12-07, #6400, `/make`, native and p-code, SP6)](redim-with-an-enum-type.md#redim-with-an-enum-type-the-enums-own-name-not-long-2026-12-07-6400-make-native-and-p-code-sp6)
- [Module scope for Types and Enums (2026-09-03)](module-scope-for-types-and-enums.md#module-scope-for-types-and-enums-2026-09-03)
- [Two modules' Private Types and Enums of one name, everywhere they can be used (2026-12-23, #8021, #7981, `/make`, native and p-code, SP6)](module-scope-for-types-and-enums.md#two-modules-private-types-and-enums-of-one-name-everywhere-they-can-be-used-2026-12-23-8021-7981-make-native-and-p-code-sp6)
- [Members qualified by the project's name (2026-12-12, #6866, `/make`, native and p-code, SP6)](members-qualified-by-the-projects-name.md#members-qualified-by-the-projects-name-2026-12-12-6866-make-native-and-p-code-sp6)
- [Three more uses of the project's name (2026-12-14, #6952, `/make`, native and p-code, SP6)](members-qualified-by-the-projects-name.md#three-more-uses-of-the-projects-name-2026-12-14-6952-make-native-and-p-code-sp6)
- [A module's or the project's name in front of a name, and whose name the project's finds (2026-12-26, #9007, `/make`, native and p-code, SP6)](members-qualified-by-the-projects-name.md#a-modules-or-the-projects-name-in-front-of-a-name-2026-12-26-9007-make-native-and-p-code-sp6)
- [What the corpus PRINTS, not just whether it parses (2026-09-03)](what-the-corpus-prints-not-just-whether-it-parses.md#what-the-corpus-prints-not-just-whether-it-parses-2026-09-03)
- [`Select Case` layout — colons, blank lines, and continuations (2026-09-03)](select-case-layout--colons-blank-lines-and-continuations.md#select-case-layout--colons-blank-lines-and-continuations-2026-09-03)
- [`Select Case` matching — the coercion rule (2026-09-03)](select-case-matching--the-coercion-rule.md#select-case-matching--the-coercion-rule-2026-09-03)
- [When working out the value raises an error, under On Error Resume Next (2026-12-23, #8129, `/make`, native and p-code, SP6)](select-case-matching--the-coercion-rule.md#when-working-out-the-value-raises-an-error-under-on-error-resume-next-2026-12-23-8129-make-native-and-p-code-sp6)
- [In-box constants: the library qualifier selects (2026-09-03)](in-box-constants-the-library-qualifier-selects.md#in-box-constants-the-library-qualifier-selects-2026-09-03)
- [VBA's modules in front of a function: `Strings.Len`, `DateTime.Now` (2026-12-30, `/make`, native and p-code, SP6)](in-box-constants-the-library-qualifier-selects.md#vbas-modules-in-front-of-a-function-stringslen-datetimenow-2026-12-30-make-native-and-p-code-sp6)
- [String literals: `""` is the only escape (2026-09-04)](string-literals--is-the-only-escape.md#string-literals--is-the-only-escape-2026-09-04)
- [`Sub Main` as a startup object (2026-09-04, #210)](sub-main-as-a-startup-object.md#sub-main-as-a-startup-object-2026-09-04-210)
- [What a `.vbp` tolerates, and the one key for a non-code file (2026-09-04)](what-a-vbp-tolerates-and-the-one-key-for-a-non-code-file.md#what-a-vbp-tolerates-and-the-one-key-for-a-non-code-file-2026-09-04)
- [A copy of a `.vbp` built elsewhere: which relative paths it needs (2026-11-21, #749, SP6)](what-a-vbp-tolerates-and-the-one-key-for-a-non-code-file.md#a-copy-of-a-vbp-built-elsewhere-which-relative-paths-it-needs-2026-11-21-749-sp6)
- [Which paths in a project VB6 opens, building it and opening it (2026-12-22, `/make` and IDE, SP6)](which-paths-in-a-project-vb6-opens.md#which-paths-in-a-project-vb6-opens-building-it-and-opening-it-2026-12-22-make-and-ide-sp6)
- [What a project's Debugging tab saves (2026-12-22, #6812, IDE, SP6)](what-a-projects-debugging-tab-saves.md#what-a-projects-debugging-tab-saves-2026-12-22-6812-ide-sp6)
- [Serialization / file-format fidelity (2026-08-11)](serialization--file-format-fidelity.md#serialization--file-format-fidelity-2026-08-11)
- [An OCX-bearing form, saved by HexIDE and opened by vb6.exe (2026-11-21, #160, SP6)](serialization--file-format-fidelity.md#an-ocx-bearing-form-saved-by-hexide-and-opened-by-vb6exe-2026-11-21-160-sp6)
- [The same OCX-bearing form, edited in HexIDE, opened by vb6.exe (2026-11-21, #160, SP6)](serialization--file-format-fidelity.md#the-same-ocx-bearing-form-edited-in-hexide-opened-by-vb6exe-2026-11-21-160-sp6)
- [Four of the open questions answered: Q6, Q8, Q11 and Q13 (2026-11-21, #21, IDE, SP6)](serialization--file-format-fidelity.md#four-of-the-open-questions-answered-q6-q8-q11-and-q13-2026-11-21-21-ide-sp6)
- [The OLE container, the Data control, and two controls with one name (2026-10-12, #856, `/make` and IDE, SP6)](the-ole-container-the-data-control-and-two-controls-with-one-name.md#the-ole-container-the-data-control-and-two-controls-with-one-name-2026-10-12-856-make-and-ide-sp6)
- [The rows that were owed: a same-type pair under `/make`, and the empty container's save (2026-11-21, #856, SP6)](the-ole-container-the-data-control-and-two-controls-with-one-name.md#the-rows-that-were-owed-a-same-type-pair-under-make-and-the-empty-containers-save-2026-11-21-856-sp6)
- [The OLE container: an empty container's run-time defaults (2026-11-22, #858, SP6)](the-ole-container-the-data-control-and-two-controls-with-one-name.md#an-empty-containers-run-time-defaults-2026-11-22-858-sp6)
- [The OLE container: an embedded Package, recaptured (2026-12-07, #858, IDE, SP6)](the-ole-container-an-embedded-package-recaptured.md#the-ole-container-an-embedded-package-recaptured-2026-12-07-858-ide-sp6)
- [Unsuffixed float literals, and comparing Double with Single (2026-09-03)](unsuffixed-float-literals-and-comparing-double-with-single.md#unsuffixed-float-literals-and-comparing-double-with-single-2026-09-03)
- [Numeric type pairs — five arithmetic tables, and comparison is a sixth (2026-09-03)](numeric-type-pairs--five-arithmetic-tables-and-comparison-is-a-sixth.md#numeric-type-pairs--five-arithmetic-tables-and-comparison-is-a-sixth-2026-09-03)
- [A Date compared with a number, a Boolean or Empty, and Null beside anything (2026-12-23, #7912, `/make`, native and p-code, SP6)](a-date-compared-with-a-number.md#a-date-compared-with-a-number-a-boolean-or-empty-and-null-beside-anything-2026-12-23-7912-make-native-and-p-code-sp6)
- [`\` and `Mod` past a Long, the smallest value over -1, and minus a Decimal (2026-12-23, #7972, `/make`, native and p-code, SP6)](numeric-type-pairs--five-arithmetic-tables-and-comparison-is-a-sixth.md#-and-mod-past-a-long-the-smallest-value-over--1-and-minus-a-decimal-2026-12-23-7972-make-native-and-p-code-sp6)
- [A String compared with a number (2026-11-14, #211)](a-string-compared-with-a-number.md#a-string-compared-with-a-number-2026-11-14-211)
- [Module-name uniqueness is per-project, and filenames are free (2026-09-07)](module-name-uniqueness-is-per-project-and-filenames-are-free.md#module-name-uniqueness-is-per-project-and-filenames-are-free-2026-09-07)
- [The named constants of the control libraries, all 896 of them (2026-12-26, #9017, `/make`, native, SP6)](the-named-constants-of-the-control-libraries.md#the-named-constants-of-the-control-libraries-all-896-of-them-2026-12-26-9017-make-native-sp6)
- [Qualified type names: a `Type` never shadows the qualifier (2026-09-19)](qualified-type-names-a-type-never-shadows-the-qualifier.md#qualified-type-names-a-type-never-shadows-the-qualifier-2026-09-19)
- [What `/make` writes to `/out`, and what "Line N" counts (2026-09-19)](what-make-writes-to-out-and-what-line-n-counts.md#what-make-writes-to-out-and-what-line-n-counts-2026-09-19)
- [A `.vbp` item line has two shapes, and the keys do not agree on which (2026-09-20)](a-vbp-item-line-has-two-shapes-and-the-keys-do-not-agree-on-which.md#a-vbp-item-line-has-two-shapes-and-the-keys-do-not-agree-on-which-2026-09-20)
- [When a document gets a file, and what a dangling `Startup=` does (2026-09-20, #489)](when-a-document-gets-a-file-and-what-a-dangling-startup-does.md#when-a-document-gets-a-file-and-what-a-dangling-startup-does-2026-09-20-489)
- [What starts when `Startup=` is missing, or names nothing (2026-12-23, #8012, `/make`, native and p-code, SP6, and the IDE)](when-a-document-gets-a-file-and-what-a-dangling-startup-does.md#what-starts-when-startup-is-missing-or-names-nothing-2026-12-23-8012-make-native-and-p-code-sp6-and-the-ide)
- [A name in another case in a .vbp or a .frm (2026-11-17, #823, #824, SP6)](a-name-in-another-case-in-a-vbp-or-a-frm.md#a-name-in-another-case-in-a-vbp-or-a-frm-2026-11-17-823-824-sp6)
- [A type character on a name the program also declares: `Left$` beside a user `Left` (2026-10-11)](a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left.md#a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left-2026-10-11)
- [Other library functions beside a parameterless project function of the same name (2026-12-22, #7582, SP6)](a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left.md#other-library-functions-beside-a-parameterless-project-function-of-the-same-name-2026-12-22-7582-sp6)
- [A running program's locale is the user's regional settings (2026-10-12, #777)](a-running-programs-locale-is-the-users-regional-settings.md#a-running-programs-locale-is-the-users-regional-settings-2026-10-12-777)
- [Numbers under five more regional formats: NLS, not ICU (2026-12-22, #7648, SP6)](a-running-programs-locale-is-the-users-regional-settings.md#numbers-under-five-more-regional-formats-2026-12-22-7648-make-native-and-p-code-sp6)
- [Fixed number masks beyond Decimal range (#2118)](format-of-a-number-beyond-decimals-range.md)
- [Turning a number or a date into text (2026-10-12, #772, #771)](turning-a-number-or-a-date-into-text.md#turning-a-number-or-a-date-into-text-2026-10-12-772-771)
- [A Double or a Single converted to Decimal (2026-11-15, #4012)](a-double-or-a-single-converted-to-decimal.md#a-double-or-a-single-converted-to-decimal-2026-11-15-4012)
- [The members every control has, on thirty-seven of them (2026-12-26, #9011, `/make`, native and p-code, SP6)](the-members-every-control-has.md#the-members-every-control-has-on-thirty-seven-of-them-2026-12-26-9011-make-native-and-p-code-sp6)
- [A control where a value is wanted is its default member (2026-10-12, #790)](a-control-where-a-value-is-wanted-is-its-default-member.md#a-control-where-a-value-is-wanted-is-its-default-member-2026-10-12-790)
- [Each intrinsic control's default member (2026-11-21, #790, SP6)](a-control-where-a-value-is-wanted-is-its-default-member.md#each-intrinsic-controls-default-member-2026-11-21-790-sp6)
- [A control printed, written to a file, and joined with `&` (2026-11-23, #5385, SP6)](a-control-where-a-value-is-wanted-is-its-default-member.md#a-control-printed-written-to-a-file-and-joined-with--2026-11-23-5385-sp6)
- [A control given to a function, a statement or a method (2026-12-23, #8112, SP6)](a-control-where-a-value-is-wanted-is-its-default-member.md#a-control-given-to-a-function-a-statement-or-a-method-2026-12-23-8112-sp6)
- [A control set through its form, a field or an array (2026-12-24, #8114 and #790, SP6)](a-control-where-a-value-is-wanted-is-its-default-member.md#a-control-set-through-its-form-a-field-or-an-array-2026-12-24-8114-and-790-sp6)
- [`Nothing` in a Variant is 13 in a sum and 91 elsewhere (2026-12-25, `/make`, native and p-code, SP6)](a-control-where-a-value-is-wanted-is-its-default-member.md#nothing-in-a-variant-is-13-in-a-sum-and-91-elsewhere-2026-12-25-make-native-and-p-code-sp6)
- [A Label's colours, read back and painted (2026-10-12, #795)](a-labels-colours-read-back-and-painted.md#a-labels-colours-read-back-and-painted-2026-10-12-795)
- [A Label's colours: re-measured on SP6, with a game's order (2026-11-19, #4965)](a-labels-colours-read-back-and-painted.md#re-measured-on-sp6-with-a-games-order-2026-11-19-4965)
- [Seven system colours (2026-10-22, #908)](seven-system-colours.md#seven-system-colours-2026-10-22-908)
- [All 25 system colours on Windows 10 (2026-11-23, #5410, SP6)](all-25-system-colours-on-windows-10.md#all-25-system-colours-on-windows-10-2026-11-23-5410-sp6)
- [The fonts a form names (2026-10-17, #1132, #1133)](the-fonts-a-form-names.md#the-fonts-a-form-names-2026-10-17-1132-1133)
- [Every face Screen.Fonts lists, and the charset it sets (2026-12-14, #6968, SP6)](the-fonts-a-form-names.md#every-face-screenfonts-lists-and-the-charset-it-sets-2026-12-14-6968-sp6)
- [A Label's border (2026-10-17, #1077)](a-labels-border.md#a-labels-border-2026-10-17-1077)
- [The 3-D and flat edges of a CheckBox, OptionButton, TextBox and CommandButton (2026-11-21, #918, SP6)](the-3-d-and-flat-edges-of-a-checkbox-optionbutton-textbox-and-commandbutton.md#the-3-d-and-flat-edges-of-a-checkbox-optionbutton-textbox-and-commandbutton-2026-11-21-918-sp6)
- [A Label's BorderStyle at run time (2026-11-18, #4647, SP6)](a-labels-border.md#a-labels-borderstyle-at-run-time-2026-11-18-4647-sp6)
- [A Shape's border and fill, and an Image's border (2026-12-26, #8907)](a-shapes-border-and-fill-and-an-images-border.md#a-shapes-border-and-fill-and-an-images-border-2026-12-26-8907)
- [The edge, the rows and the heights of list and combo boxes (2026-12-26, #8908)](the-edge-the-rows-and-the-heights-of-list-and-combo-boxes.md#the-edge-the-rows-and-the-heights-of-list-and-combo-boxes-2026-12-26-8908)
- [HScrollBar and VScrollBar: the arrows, the track and the thumb (2026-12-26, #8906)](hscrollbar-and-vscrollbar-the-arrows-the-track-and-the-thumb.md#hscrollbar-and-vscrollbar-the-arrows-the-track-and-the-thumb-2026-12-26-8906)
- [Pictures on a CheckBox and an OptionButton, and what code may do with them (2026-12-26, #8896)](pictures-on-a-checkbox-and-an-optionbutton.md#pictures-on-a-checkbox-and-an-optionbutton-and-what-code-may-do-with-them-2026-12-26-8896)
- [The dotted line of the control with the focus, and where a mark's caption begins (2026-12-26, #9009, `/make`, native code, SP6)](the-dotted-line-of-the-control-with-the-focus.md#the-dotted-line-of-the-control-with-the-focus-and-where-a-marks-caption-begins-2026-12-26-9009-make-native-code-sp6)
- [A CheckBox and an OptionButton drawn as buttons, and Alignment 1 (2026-12-25, #8902)](a-checkbox-and-an-optionbutton-drawn-as-buttons.md#a-checkbox-and-an-optionbutton-drawn-as-buttons-and-alignment-1-2026-12-25-8902)
- [Appearance, BorderStyle and Alignment set in code (2026-12-25, #8905)](appearance-borderstyle-and-alignment-set-in-code.md#appearance-borderstyle-and-alignment-set-in-code-2026-12-25-8905)
- [A Label's Alignment at run time (2026-11-18, #4604, SP6)](a-labels-alignment-at-run-time.md#a-labels-alignment-at-run-time-2026-11-18-4604-sp6)
- [A caption's access key (2026-10-22, #920)](a-captions-access-key.md#a-captions-access-key-2026-10-22-920)
- [With Windows' keyboard cues off (2026-11-21, #919, SP6)](a-captions-access-key.md#with-windows-keyboard-cues-off-2026-11-21-919-sp6)
- [Where an access key goes (2026-12-23, #7908, `/make`, native and p-code, SP6, real keys)](a-captions-access-key.md#where-an-access-key-goes-2026-12-23-7908-make-native-and-p-code-sp6-real-keys)
- [MousePointer's names and pointers (2026-10-22, #120)](mousepointers-names-and-pointers.md#mousepointers-names-and-pointers-2026-10-22-120)
- [The comments VB6 writes after enumerated values (2026-11-21, #21, IDE, SP6)](the-comments-vb6-writes-after-enumerated-values.md#the-comments-vb6-writes-after-enumerated-values-2026-11-21-21-ide-sp6)
- [RGB, QBColor and MsgBox's style (2026-10-12)](rgb-qbcolor-and-msgboxs-style.md#rgb-qbcolor-and-msgboxs-style-2026-10-12)
- [A message box is modal to the whole program (2026-11-21, #834, SP6)](rgb-qbcolor-and-msgboxs-style.md#a-message-box-is-modal-to-the-whole-program-2026-11-21-834-sp6)
- [vbMsgBoxRight and vbMsgBoxRtlReading: the box's layout (2026-11-14, #3014)](rgb-qbcolor-and-msgboxs-style.md#vbmsgboxright-and-vbmsgboxrtlreading-the-boxs-layout-2026-11-14-3014)
- [Enter, Escape and the default-button bits (2026-11-21, #827, SP6)](rgb-qbcolor-and-msgboxs-style.md#enter-escape-and-the-default-button-bits-2026-11-21-827-sp6)
- [Where the next key goes once a box is closed (2026-12-28, #9122, #9123, `/make`, SP6, real keys)](rgb-qbcolor-and-msgboxs-style.md#where-the-next-key-goes-once-a-box-is-closed-2026-12-28-9122-9123-make-sp6-real-keys)
- [What `Enabled` reads while a box waits, and a form loaded then (2026-12-22, #7583, `/make`, native and p-code, SP6)](rgb-qbcolor-and-msgboxs-style.md#what-enabled-reads-while-a-box-waits-and-a-form-loaded-then-2026-12-22-7583-make-native-and-p-code-sp6)
- [The same box in the IDE (2026-12-22, #7583, SP6)](rgb-qbcolor-and-msgboxs-style.md#the-same-box-in-the-ide-2026-12-22-7583-sp6)
- [Identifier case (2026-10-12, #811)](identifier-case.md#identifier-case-2026-10-12-811)
- [A name holding a Windows-1252 letter (2026-12-08, #6599, `/make`, native and p-code, SP6)](a-name-holding-a-windows-1252-letter.md#a-name-holding-a-windows-1252-letter-2026-12-08-6599-make-native-and-p-code-sp6)
- [Member attributes: where VB6 attaches them, and what its IDE writes (2026-10-13, #273)](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#member-attributes-where-vb6-attaches-them-and-what-its-ide-writes-2026-10-13-273)
- [On SP6: the load-and-save shapes and which saves write a module (2026-11-21, #1675, IDE, SP6)](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#on-sp6-the-load-and-save-shapes-and-which-saves-write-a-module-2026-11-21-1675-ide-sp6)
- [On SP6: the eleven shapes left (2026-12-22, #1675, IDE, SP6)](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#on-sp6-the-eleven-shapes-left-2026-12-22-1675-ide-sp6)
- [On SP6: the Procedure Attributes dialog's rows, and which member it opens on (2026-12-25, #1675, IDE, SP6)](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#on-sp6-the-procedure-attributes-dialogs-rows-and-which-member-it-opens-on-2026-12-25-1675-ide-sp6)
- [Procedure Attributes: a description on code page 932, and the escapes the dialog reads (2026-12-08, #6196, IDE, SP6)](procedure-attributes-a-description-on-code-page-932-and-the-escapes-the-dialog-reads.md#procedure-attributes-a-description-on-code-page-932-and-the-escapes-the-dialog-reads-2026-12-08-6196-ide-sp6)
- [A description on code pages 936, 949 and 950 (2026-12-25, #6506, IDE, SP6)](procedure-attributes-a-description-on-code-page-932-and-the-escapes-the-dialog-reads.md#a-description-on-code-pages-936-949-and-950-2026-12-25-6506-ide-sp6)
- [Procedure Attributes: every control character, and the escapes and split characters on code page 932 (2026-12-08, #6196, IDE, SP6)](procedure-attributes-every-control-character-and-the-escapes-and-split-characters-on-code-page-932.md#procedure-attributes-every-control-character-and-the-escapes-and-split-characters-on-code-page-932-2026-12-08-6196-ide-sp6)
- [A description of more than 254 bytes loaded from a file, and U+0080 to U+009F and U+0000 (2026-12-25, #6506, IDE, SP6)](procedure-attributes-every-control-character-and-the-escapes-and-split-characters-on-code-page-932.md#a-description-of-more-than-254-bytes-loaded-from-a-file-and-u0080-to-u009f-and-u0000-2026-12-25-6506-ide-sp6)
- [Resume Next into a block (2026-10-12, #839)](resume-next-into-a-block.md#resume-next-into-a-block-2026-10-12-839)
- [A typed selector and a Variant one (2026-10-13, #839 review round two)](a-typed-selector-and-a-variant-one.md#a-typed-selector-and-a-variant-one-2026-10-13-839-review-round-two)
- [A With-relative For counter (2026-12-12, #6679, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#a-with-relative-for-counter-2026-12-12-6679-make-native-and-p-code-sp6)
- [The other With-relative targets (2026-12-12, #6804, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#the-other-with-relative-targets-2026-12-12-6804-make-native-and-p-code-sp6)
- [Round two: the rest of what HexIDE refused (2026-12-12, #6804, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#round-two-the-rest-of-what-hexide-refused-2026-12-12-6804-make-native-and-p-code-sp6)
- [Round three: an element counter's index is evaluated again at every `Next` (2026-12-12, #6804, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#round-three-an-element-counters-index-is-evaluated-again-at-every-next-2026-12-12-6804-make-native-and-p-code-sp6)
- [Round four: other element types, a Variant holding an array, and typed and `!` selectors (2026-12-13, #6920, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#round-four-other-element-types-a-variant-holding-an-array-and-typed-and--selectors-2026-12-13-6920-make-native-and-p-code-sp6)
- [Round five: the remaining element types, two more index counts, and a type character that doesn't match (2026-12-13, #6920, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#round-five-the-remaining-element-types-two-more-index-counts-and-a-type-character-that-doesnt-match-2026-12-13-6920-make-native-and-p-code-sp6)
- [Round six: a whole `Type` element, a field through an indexed element, and type characters on Variants (2026-12-13, #6920, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#round-six-a-whole-type-element-a-field-through-an-indexed-element-and-type-characters-on-variants-2026-12-13-6920-make-native-and-p-code-sp6)
- [Round seven: fixed-length String and object elements (2026-12-13, #6920, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#round-seven-fixed-length-string-and-object-elements-2026-12-13-6920-make-native-and-p-code-sp6)
- [Round eight: a With-relative counter named on `Next` (2026-12-14, #6920, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#round-eight-a-with-relative-counter-named-on-next-2026-12-14-6920-make-native-and-p-code-sp6)
- [A bang member with an index (2026-12-14, #6965, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#a-bang-member-with-an-index-2026-12-14-6965-make-native-and-p-code-sp6)
- [An array element as the counter, outside `With` (2026-12-22, #7884, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#an-array-element-as-the-counter-outside-with-2026-12-22-7884-make-native-and-p-code-sp6)
- [An array element in a `Next` list, and `Resume` at `Next` after the header failed (2026-12-23, #7884, `/make`, native and p-code, SP6)](a-with-relative-for-counter.md#an-array-element-in-a-next-list-and-resume-at-next-after-the-header-failed-2026-12-23-7884-make-native-and-p-code-sp6)
- [Fixed-length Strings, objects, a Type, a call's array and a ParamArray as the counter (2026-12-25, #8374, `/make`, native and p-code, and IDE, SP6)](a-with-relative-for-counter.md#fixed-length-strings-objects-a-type-a-calls-array-and-a-paramarray-as-the-counter-2026-12-25-8374-make-native-and-p-code-and-ide-sp6)
- [The rest of the intrinsics, and a test for Doubles (2026-11-21, #985, SP6)](a-typed-selector-and-a-variant-one.md#the-rest-of-the-intrinsics-and-a-test-for-doubles-2026-11-21-985-sp6)
- [Len of a qualified variable, a field and an element (2026-12-12, #6866, `/make`, native and p-code, SP6)](a-typed-selector-and-a-variant-one.md#len-of-a-qualified-variable-a-field-and-an-element-2026-12-12-6866-make-native-and-p-code-sp6)
- [Len of a nested field, a With-relative field, a type character and a class's member (2026-12-14, #6947, `/make`, native and p-code, SP6)](a-typed-selector-and-a-variant-one.md#len-of-a-nested-field-a-with-relative-field-a-type-character-and-a-classs-member-2026-12-14-6947-make-native-and-p-code-sp6)
- [A built-in constant's type, and FormatDateTime given one (2026-12-22, #7582, SP6)](a-typed-selector-and-a-variant-one.md#a-built-in-constants-type-and-formatdatetime-given-one-2026-12-22-7582-sp6)
- [A Collection's Count, a division, two Variants, and a Function declared As an Enum (2026-12-23, #7946, #7927, `/make`, native and p-code, SP6)](a-typed-selector-and-a-variant-one.md#a-collections-count-a-division-two-variants-and-a-function-declared-as-an-enum-2026-12-23-7946-7927-make-native-and-p-code-sp6)
- [Attribute lines inside a procedure (2026-10-12, #832)](attribute-lines-inside-a-procedure.md#attribute-lines-inside-a-procedure-2026-10-12-832)
- [What a condition is (2026-10-12, #847)](what-a-condition-is.md#what-a-condition-is-2026-10-12-847)
- [A typed parameter given a value of another type (2026-10-13, #874)](a-typed-parameter-given-a-value-of-another-type.md#a-typed-parameter-given-a-value-of-another-type-2026-10-13-874)
- [A member call inside While...Wend (2026-10-13, #882)](a-member-call-inside-whilewend.md#a-member-call-inside-whilewend-2026-10-13-882)
- [Subscripts, bounds, and a method called from Class_Initialize (2026-10-12, #760, #849, #850)](subscripts-bounds-and-a-method-called-from-class_initialize.md#subscripts-bounds-and-a-method-called-from-class_initialize-2026-10-12-760-849-850)
- [An object used as a value (2026-10-12, #174)](an-object-used-as-a-value.md#an-object-used-as-a-value-2026-10-12-174)
- [A default member's value compared with a String (2026-11-14, #174's review)](an-object-used-as-a-value.md#a-default-members-value-compared-with-a-string-2026-11-14-174s-review)
- [Through an `As Object` variable (2026-11-16, #174's review)](an-object-used-as-a-value.md#through-an-as-object-variable-2026-11-16-174s-review)
- [The native build's hidden switches, and where `VB6.EXE` finds C2 and LINK (2026-10-13)](the-native-builds-hidden-switches-and-where-vb6exe-finds-c2-and-link.md#the-native-builds-hidden-switches-and-where-vb6exe-finds-c2-and-link-2026-10-13)
- [The command lines VB6 gives C2 and LINK, and where the switches go (2026-11-21, #978, `/make`, SP6)](the-native-builds-hidden-switches-and-where-vb6exe-finds-c2-and-link.md#the-command-lines-vb6-gives-c2-and-link-and-where-the-switches-go-2026-11-21-978-make-sp6)
- [A Function that returns an array (2026-10-13, #975)](a-function-that-returns-an-array.md#a-function-that-returns-an-array-2026-10-13-975)
- [Arrays copy wherever VB6 stores one (2026-10-14, #970)](arrays-copy-wherever-vb6-stores-one.md#arrays-copy-wherever-vb6-stores-one-2026-10-14-970)
- [When ReDim and Erase let an array's objects go (2026-12-23, #7929, `/make`, native and p-code, SP6)](arrays-copy-wherever-vb6-stores-one.md#when-redim-and-erase-let-an-arrays-objects-go-2026-12-23-7929-make-native-and-p-code-sp6)
- [What a store into a Const is (2026-10-14, #1003)](what-a-store-into-a-const-is.md#what-a-store-into-a-const-is-2026-10-14-1003)
- [Another module's Public names, bare (2026-10-14, #880)](another-modules-public-names-bare.md#another-modules-public-names-bare-2026-10-14-880)
- [A variable written with its module's name, passed ByRef (2026-12-23, #7920, `/make`, native and p-code, SP6)](another-modules-public-names-bare.md#a-variable-written-with-its-modules-name-passed-byref-2026-12-23-7920-make-native-and-p-code-sp6)
- [A bare name that a library constant has too (2026-12-23, #7925, `/make`, native and p-code, SP6)](another-modules-public-names-bare.md#a-bare-name-that-a-library-constant-has-too-2026-12-23-7925-make-native-and-p-code-sp6)
- [A control's position at run time (2026-10-14, #933)](a-controls-position-at-run-time.md#a-controls-position-at-run-time-2026-10-14-933)
- [A list's Height fits whole rows as soon as it's assigned (2026-12-25, #7864, `/make`, native and p-code, SP6)](a-lists-height-fits-whole-rows.md#a-lists-height-fits-whole-rows-as-soon-as-its-assigned-2026-12-25-7864-make-native-and-p-code-sp6)
- [Mouse events (2026-10-14, #974)](mouse-events.md#mouse-events-2026-10-14-974)
- [Mouse events: a transparent Label takes the pointer across its whole rectangle (2026-11-19, #4966, SP6)](mouse-events.md#a-transparent-label-takes-the-pointer-across-its-whole-rectangle-2026-11-19-4966-sp6)
- [A press on a control's border raises nothing (2026-12-25, #8069, `/make`, native and p-code, SP6)](mouse-events.md#a-press-on-a-controls-border-raises-nothing-2026-12-25-8069-make-native-and-p-code-sp6)
- [A click with real input: where Click and DblClick fall (2026-10-22, #1364)](a-click-with-real-input-where-click-and-dblclick-fall.md#a-click-with-real-input-where-click-and-dblclick-fall-2026-10-22-1364)
- [A right and a middle click on a control (2026-11-20, #4965, SP6)](a-click-with-real-input-where-click-and-dblclick-fall.md#a-right-and-a-middle-click-on-a-control-2026-11-20-4965-sp6)
- [A UserControl's own members, bare and behind `UserControl.` (2026-12-23, #7123, #8207, `/make`, native and p-code, SP6)](a-usercontrols-own-members.md)
- [`UserControl` as a value, and `Me` beside it (2026-12-25, #7589, `/make`, native and p-code, SP6)](a-usercontrols-own-members.md#usercontrol-as-a-value-and-me-beside-it-2026-12-25-7589-make-native-and-p-code-sp6)
- [The border of each control, 3-D and flat, read from the screen (2026-12-23, #7123, `/make`, native and p-code, SP6)](the-border-of-each-control-3-d-and-flat.md)
- [A UserControl's own mouse events with real input (2026-12-23, #7936, `/make`, native and p-code, SP6)](a-usercontrols-own-mouse-events.md)
- [Clicks on a windowless control, and a handler that changes what's under the pointer (the same day)](a-usercontrols-own-mouse-events.md#clicks-on-a-windowless-control-and-a-handler-that-changes-whats-under-the-pointer-the-same-day)
- [The focus inside a UserControl: where it goes, and the events (2026-12-23, #8063, `/make`, native and p-code, SP6)](the-focus-inside-a-usercontrol.md)
- [A LostFocus that moves the focus: by Tab, by a click and by code (2026-12-27, #9092, `/make`, SP6, real keys and clicks)](a-lostfocus-that-moves-the-focus.md#a-lostfocus-that-moves-the-focus-by-tab-by-a-click-and-by-code-2026-12-27-9092-make-sp6-real-keys-and-clicks)
- [What a handler reads, and does, while a form comes back or unloads (2026-12-23, #8063, `/make`, native and p-code, SP6)](the-focus-inside-a-usercontrol.md#what-a-handler-reads-and-does-while-a-form-comes-back-or-unloads-2026-12-23-8063-make-native-and-p-code-sp6)
- [A handler that moves the focus on, shows another form, or unloads its own (2026-12-23, #8063, `/make`, native and p-code, SP6)](the-focus-inside-a-usercontrol.md#a-handler-that-moves-the-focus-on-shows-another-form-or-unloads-its-own-2026-12-23-8063-make-native-and-p-code-sp6)
- [A UserControl's own keys, and its KeyPreview (2026-12-23, #8195, `/make`, native and p-code, SP6)](a-usercontrols-own-keys-and-keypreview.md)
- [KeyPreview with a RichTextBox, an MSFlexGrid or a MonthView focused (2026-12-25, #8178, `/make`, native and p-code, SP6)](keypreview-with-a-richtextbox-an-msflexgrid-or-a-monthview-focused.md#keypreview-with-a-richtextbox-an-msflexgrid-or-a-monthview-focused-2026-12-25-8178-make-native-and-p-code-sp6)
- [A click on a Shape or a Line with real input (2026-12-23, #7979, `/make`, native and p-code, SP6)](a-click-on-a-shape-or-a-line.md)
- [A ListBox's Click: a left press on an item, or code or a key that moves the selection (2026-10-22, #1374)](a-listboxs-click-a-left-press-on-an-item-or-code-or-a-key-that-moves-the-selection.md#a-listboxs-click-a-left-press-on-an-item-or-code-or-a-key-that-moves-the-selection-2026-10-22-1374)
- [A ListBox's Selected, SelCount and Text, with MultiSelect and without (2026-10-22, #1395)](a-listboxs-selected-selcount-and-text-with-multiselect-and-without.md#a-listboxs-selected-selcount-and-text-with-multiselect-and-without-2026-10-22-1395)
- [A multi-select ListBox: more keys, Shift with a drag, Ctrl+Shift+click, Selected() from code, and items added or removed around the focus (2026-11-21, #1424, SP6)](a-listboxs-selected-selcount-and-text-with-multiselect-and-without.md#more-keys-shift-with-a-drag-ctrlshiftclick-selected-from-code-and-items-added-or-removed-around-the-focus-2026-11-21-1424-sp6)
- [A ListBox's Scroll event: what raises it, and what doesn't (2026-11-06, #3275)](a-listboxs-scroll-event.md#a-listboxs-scroll-event-what-raises-it-and-what-doesnt-2026-11-06-3275)
- [A MultiSelect list's TopIndex, and TopIndex before the form is shown (2026-11-15, #3986)](a-listboxs-scroll-event.md#a-multiselect-lists-topindex-and-topindex-before-the-form-is-shown-2026-11-15-3986)
- [Keys, letters, the wheel and the scroll bar on every kind of list (2026-12-23, #8139, `/make`, native and p-code, SP6)](a-listboxs-scroll-event.md#keys-letters-the-wheel-and-the-scroll-bar-on-every-kind-of-list-2026-12-23-8139-make-native-and-p-code-sp6)
- [What letters and digits typed into a list find, sorted or not (2026-12-23, #8139, `/make`, native and p-code, SP6)](a-listboxs-scroll-event.md#what-letters-and-digits-typed-into-a-list-find-sorted-or-not-2026-12-23-8139-make-native-and-p-code-sp6)
- [A list with a row shown in part, and a letter that finds the selected item (2026-12-23, #8139, `/make`, native and p-code, SP6)](a-listboxs-scroll-event.md#a-list-with-a-row-shown-in-part-and-a-letter-that-finds-the-selected-item-2026-12-23-8139-make-native-and-p-code-sp6)
- [A ListBox's Page Up, Selected and Text, checkboxes and columns (2026-11-16, #3986)](a-listboxs-page-up-checkboxes-and-columns.md#a-listboxs-page-up-selected-and-text-checkboxes-and-columns-2026-11-16-3986)
- [A ListBox's selected and focused items, drawn (2026-11-23, #5473, SP6)](a-listboxs-selected-and-focused-items-drawn.md#a-listboxs-selected-and-focused-items-drawn-2026-11-23-5473-sp6)
- [A checkbox list's SelCount, Selected and ListIndex through AddItem and RemoveItem (2026-11-20, #4209's review)](a-listboxs-page-up-checkboxes-and-columns.md#a-checkbox-lists-selcount-selected-and-listindex-through-additem-and-removeitem-2026-11-20-4209s-review)
- [A checkbox ListBox's rows per page at run time (2026-12-08, #6493, IDE, SP6)](a-checkbox-listboxs-rows-per-page.md#a-checkbox-listboxs-rows-per-page-at-run-time-2026-12-08-6493-ide-sp6)
- [Selected on a MultiSelect ListBox scrolls the item into view (2026-11-16, #4229, SP6 native and p-code)](selected-on-a-multiselect-listbox-scrolls-the-item-into-view.md#selected-on-a-multiselect-listbox-scrolls-the-item-into-view-2026-11-16-4229-sp6-native-and-p-code)
- [A list member's error called directly or through As Object (2026-11-20, #5117, SP6)](a-lists-members-listcount-list.md#called-directly-or-through-as-object-2026-11-20-5117-sp6)
- [Other ways in: a Collection item, a function's result and CallByName (2026-11-21, #5135, SP6)](a-lists-members-listcount-list.md#other-ways-in-a-collection-item-a-functions-result-and-callbyname-2026-11-21-5135-sp6)
- [Where a failed List(i) = x leaves the selection (2026-11-21, #5134, SP6)](a-lists-members-listcount-list.md#where-a-failed-listi--x-leaves-the-selection-2026-11-21-5134-sp6)
- [A late-bound failed List(-2) = x and the selection (2026-11-21, #5134, SP6)](a-lists-members-listcount-list.md#a-late-bound-failed-list-2--x-and-the-selection-2026-11-21-5134-sp6)
- [One handler at a time (2026-10-14, #766)](one-handler-at-a-time.md#one-handler-at-a-time-2026-10-14-766)
- [Unload Me (2026-10-14, #973)](unload-me.md#unload-me-2026-10-14-973)
- [Overflow edges (2026-10-14, #234)](overflow-edges.md#overflow-edges-2026-10-14-234)
- [Thousands separators in numeric Strings (2026-10-24, #1446)](thousands-separators-in-numeric-strings.md#thousands-separators-in-numeric-strings-2026-10-24-1446)
- [A String in arithmetic (2026-10-14, #1047, #770)](a-string-in-arithmetic.md#a-string-in-arithmetic-2026-10-14-1047-770)
- [A control as an operand (2026-11-23, #5504, SP6)](a-control-as-an-operand.md#a-control-as-an-operand-2026-11-23-5504-sp6)
- [Several forms: load, show, hide, modal, and when the run ends (2026-10-14, #822)](several-forms-load-show-hide-modal-and-when-the-run-ends.md#several-forms-load-show-hide-modal-and-when-the-run-ends-2026-10-14-822)
- [A form's name as a type: New, As New, an Object and an interface (2026-11-18, #4598, SP6)](several-forms-load-show-hide-modal-and-when-the-run-ends.md#a-forms-name-as-a-type-new-as-new-an-object-and-an-interface-2026-11-18-4598-sp6)
- [As New on a form: Is Nothing, Unload, Set Nothing, and a module's As New (2026-11-18, #4640, SP6)](several-forms-load-show-hide-modal-and-when-the-run-ends.md#as-new-on-a-form-is-nothing-unload-set-nothing-and-a-modules-as-new-2026-11-18-4640-sp6)
- [Who owns a modal form, and what F5 brings back (2026-11-18, #4618, SP6, IDE)](several-forms-load-show-hide-modal-and-when-the-run-ends.md#who-owns-a-modal-form-and-what-f5-brings-back-2026-11-18-4618-sp6-ide)
- [What F5 runs again after Debug: an ElseIf, a Loop Until, a single-line If's tail and a Case (2026-11-21, #1079, IDE, SP6)](what-f5-runs-again-after-debug.md#what-f5-runs-again-after-debug-an-elseif-a-loop-until-a-single-line-ifs-tail-and-a-case-2026-11-21-1079-ide-sp6)
- [A form displayed, and a form behind a modal one, re-measured on the console (2026-11-18, #4744, SP6)](several-forms-load-show-hide-modal-and-when-the-run-ends.md#a-form-displayed-and-a-form-behind-a-modal-one-re-measured-on-the-console-2026-11-18-4744-sp6)
- [A click on the form behind a modal one, and what's typed next (2026-12-28, #9138, `/make`, native, SP6)](several-forms-load-show-hide-modal-and-when-the-run-ends.md#a-click-on-the-form-behind-a-modal-one-and-whats-typed-next-2026-12-28-9138-make-native-sp6)
- [An unhandled run-time error (2026-10-14, #1011)](an-unhandled-run-time-error.md#an-unhandled-run-time-error-2026-10-14-1011)
- [The number in the box, with its hex (2026-12-24, IDE, SP6)](an-unhandled-run-time-error.md#the-number-in-the-box-with-its-hex-2026-12-24-ide-sp6)
- [Closing the run-time error dialog without End or Debug (2026-11-21, #607, IDE, SP6)](closing-the-run-time-error-dialog.md#closing-the-run-time-error-dialog-without-end-or-debug-2026-11-21-607-ide-sp6)
- [Operator precedence (2026-10-15, #1074)](operator-precedence.md#operator-precedence-2026-10-15-1074)
- [Native code's `Integer Mod 2` of a negative (2026-11-23, #5504, SP6)](a-control-as-an-operand.md#native-codes-integer-mod-2-of-a-negative-2026-11-23-5504-sp6)
- [The library's `$` forms (2026-10-15, #742, #1071)](the-librarys--forms.md#the-librarys--forms-2026-10-15-742-1071)
- [`$` on the library names the rows above leave out (2026-12-26, #742, `/make`, native and p-code, SP6)](the-librarys--forms.md#-on-the-library-names-the-rows-above-leave-out-2026-12-26-742-make-native-and-p-code-sp6)
- [`Date$`, `Time$` and other names with a type character and no brackets (2026-12-23, #8138, `/make`, native and p-code, SP6)](the-librarys--forms.md#date-time-and-other-names-with-a-type-character-and-no-brackets-2026-12-23-8138-make-native-and-p-code-sp6)
- [Null, Empty and text for a number, given to the other functions (2026-12-23, #8022, `/make`, native and p-code, SP6)](the-librarys--forms.md#null-empty-and-text-for-a-number-given-to-the-other-functions-2026-12-23-8022-make-native-and-p-code-sp6)
- [Null, Empty and True for the arguments the sections above leave out (2026-12-23, #8022, `/make`, native and p-code, SP6)](the-librarys--forms.md#null-empty-and-true-for-the-arguments-the-sections-above-leave-out-2026-12-23-8022-make-native-and-p-code-sp6)
- [Str of a Date and of a Boolean: a space for a variable, none for a value (2026-12-23, #8119, `/make`, native and p-code, SP6)](the-librarys--forms.md#str-of-a-date-and-of-a-boolean-a-space-for-a-variable-none-for-a-value-2026-12-23-8119-make-native-and-p-code-sp6)
- [The Mid statement, Dir's second argument, and Time$ and Date$ on their own (2026-12-23, #8022, `/make`, native and p-code, SP6)](the-librarys--forms.md#the-mid-statement-dirs-second-argument-and-time-and-date-on-their-own-2026-12-23-8022-make-native-and-p-code-sp6)
- [Command$, Dir$, Input$ and InputB$, and Date$ and Time$ assigned to (2026-12-25, `/make`, native and p-code, SP6)](the-librarys--forms.md#command-dir-input-and-inputb-and-date-and-time-assigned-to-2026-12-25-make-native-and-p-code-sp6)
- [Move, ScaleWidth and ScaleHeight (2026-10-15, #1071)](move-scalewidth-and-scaleheight.md#move-scalewidth-and-scaleheight-2026-10-15-1071)
- [Null, text and numbers out of range (2026-12-23 and 2026-12-24, #7827, #7569, `/make`, native and p-code, SP6)](move-scalewidth-and-scaleheight.md#null-text-and-numbers-out-of-range-2026-12-23-and-2026-12-24-7827-7569-make-native-and-p-code-sp6)
- [A form's ScaleMode lines, and what a container's controls load (2026-12-22, #7769, #7771, #7772 and #7773, `/make` and IDE, SP6)](a-forms-scalemode-lines-and-the-numbers-they-save.md#a-forms-scalemode-lines-and-what-a-containers-controls-load-2026-12-22-7769-7771-7772-and-7773-make-and-ide-sp6)
- [`Left` and `Top` that cross a whole twip as a Single (2026-12-25, #7773, `/make`, native and p-code, SP6)](a-forms-scalemode-lines-and-the-numbers-they-save.md#left-and-top-that-cross-a-whole-twip-as-a-single-2026-12-25-7773-make-native-and-p-code-sp6)
- [A PictureBox's ScaleWidth and ScaleHeight, by size and border (2026-11-21, #5162, `/make`, SP6)](a-pictureboxs-scalewidth-and-scaleheight-by-size-and-border.md#a-pictureboxs-scalewidth-and-scaleheight-by-size-and-border-2026-11-21-5162-make-sp6)
- [Half-twip sizes: a PictureBox's Width and Height are whole twips first (2026-11-22, #5162, `/make`, SP6)](a-pictureboxs-scalewidth-and-scaleheight-by-size-and-border.md#half-twip-sizes-a-pictureboxs-width-and-height-are-whole-twips-first-2026-11-22-5162-make-sp6)
- [A negative or zero control size (2026-11-16, #589)](a-negative-or-zero-control-size.md#a-negative-or-zero-control-size-2026-11-16-589)
- [The same `.frm` in VB6's IDE (2026-11-16, #4179)](a-negative-or-zero-control-size.md#the-same-frm-in-vb6s-ide-2026-11-16-4179)
- [A control's minimum size (2026-11-16, #4071)](a-controls-minimum-size.md#a-controls-minimum-size-2026-11-16-4071)
- [Moving a control applies its minimum too, and loading one doesn't (2026-12-23, #7911, `/make`, native and p-code, SP6)](a-controls-minimum-size.md#moving-a-control-applies-its-minimum-too-and-loading-one-doesnt-2026-12-23-7911-make-native-and-p-code-sp6)
- [Fifteen controls, and a size under 0 (2026-12-22, #7967, `/make`, native and p-code, SP6)](a-controls-minimum-size.md#fifteen-controls-and-a-size-under-0-2026-12-22-7967-make-native-and-p-code-sp6)
- [Visible before a form is shown, by kind of control (2026-11-19, #4829)](visible-before-a-form-is-shown.md#visible-before-a-form-is-shown-by-kind-of-control-2026-11-19-4829)
- [Visible inside a hidden Frame or PictureBox on a shown form (2026-12-16, #7243, SP6)](visible-before-a-form-is-shown.md#visible-inside-a-hidden-frame-or-picturebox-on-a-shown-form-2026-12-16-7243-make-native-and-p-code-sp6)
- [Visible inside a Frame or PictureBox during Form_Load (2026-12-21, #7504, SP6)](visible-before-a-form-is-shown.md#visible-inside-a-frame-or-picturebox-during-form_load-2026-12-21-7504-make-native-and-p-code-sp6)
- [Visible during Load on an MDI form and an MDI child (2026-12-22, #7528, SP6)](visible-before-a-form-is-shown.md#visible-during-load-on-an-mdi-form-and-an-mdi-child-2026-12-22-7528-make-native-and-p-code-sp6)
- [Menus at run time, and the menu bar (2026-10-17, #1126, #1127)](menus-at-run-time-and-the-menu-bar.md#menus-at-run-time-and-the-menu-bar-2026-10-17-1126-1127)
- [Changing the bar twice before it lands, and a bar that wraps (2026-11-19, #4946)](menus-at-run-time-and-the-menu-bar.md#changing-the-bar-twice-before-it-lands-and-a-bar-that-wraps-2026-11-19-4946)
- [An MDI child's menu bar (2026-11-21, #4946, SP6)](menus-at-run-time-and-the-menu-bar.md#an-mdi-childs-menu-bar-2026-11-21-4946-sp6)
- [The colour behind the menu bar (2026-12-17, #7154, `/make`, native and p-code, SP6)](menus-at-run-time-and-the-menu-bar.md#the-colour-behind-the-menu-bar-2026-12-17-7154-make-native-and-p-code-sp6)
- [When a menu's Click is raised (2026-10-22, #1344)](when-a-menus-click-is-raised.md#when-a-menus-click-is-raised-2026-10-22-1344)
- [A menu shortcut's key events (2026-11-23, #5011, `/make`, SP6)](when-a-menus-click-is-raised.md#a-menu-shortcuts-key-events-2026-11-23-5011-make-sp6)
- [Choosing a menu item leaves Checked to the program (2026-10-18, #1158; measured by #1159)](choosing-a-menu-item-leaves-checked-to-the-program.md#choosing-a-menu-item-leaves-checked-to-the-program-2026-10-18-1158-measured-by-1159)
- [What VB6 writes for a menu in a .frm (2026-11-16, #4141, IDE)](what-vb6-writes-for-a-menu-in-a-frm.md#what-vb6-writes-for-a-menu-in-a-frm-2026-11-16-4141-ide)
- [WindowList on any menu, and on several (2026-12-31, #9355, IDE)](what-vb6-writes-for-a-menu-in-a-frm.md#windowlist-on-any-menu-and-on-several-2026-12-31-9355-ide)
- [SetFocus (2026-10-15, #1061)](setfocus.md#setfocus-2026-10-15-1061)
- [Where the focus goes when its control is disabled, hidden or unloaded (2026-12-23, #7978, `/make`, native and p-code, SP6)](setfocus.md#where-the-focus-goes-when-its-control-is-disabled-hidden-or-unloaded-2026-12-23-7978-make-native-and-p-code-sp6)
- [Validate, and leaving a control (2026-12-23, #7947 and #7948)](validate-and-leaving-a-control.md#validate-and-leaving-a-control-2026-12-23-7947-and-7948)
- [A text box's selection and the focus (2026-12-23, SP6)](a-text-boxs-selection-and-the-focus.md#a-text-boxs-selection-and-the-focus-2026-12-23-sp6)
- [Where in a combo box a click puts the caret down, and where it opens the list (2026-12-23, #8140, `/make`, native and p-code, SP6)](a-text-boxs-selection-and-the-focus.md#where-in-a-combo-box-a-click-puts-the-caret-down-and-where-it-opens-the-list-2026-12-23-8140-make-native-and-p-code-sp6)
- [The Line control (2026-10-15, #163)](the-line-control.md#the-line-control-2026-10-15-163)
- [The filesystem controls in VB6's designer (2026-11-21, #164, SP6)](the-filesystem-controls-in-vb6s-designer.md#the-filesystem-controls-in-vb6s-designer-2026-11-21-164-sp6)
- [The designer's FileListBox lists files (2026-11-21, #164, SP6)](the-filesystem-controls-in-vb6s-designer.md#the-designers-filelistbox-lists-files-2026-11-21-164-sp6)
- [The DriveListBox's and DirListBox's blocks with every property set (2026-12-03, #164, SP6)](the-filesystem-controls-in-vb6s-designer.md#the-drivelistboxs-and-dirlistboxs-blocks-with-every-property-set-2026-12-03-164-sp6)
- [The filesystem controls at run time: what they hold, and what a program's assignments raise (2026-12-07, #164, `/make`, native and p-code, SP6)](the-filesystem-controls-at-run-time.md#the-filesystem-controls-at-run-time-what-they-hold-and-what-a-programs-assignments-raise-2026-12-07-164-make-native-and-p-code-sp6)
- [Refresh on the FileListBox, DirListBox and DriveListBox (2026-12-24, #8259, `/make`, native and p-code, SP6)](the-filesystem-controls-at-run-time.md#refresh-on-the-three-lists-2026-12-24-8259-make-native-and-p-code-sp6)
- [The DriveListBox with a second drive: when Change is raised (2026-12-07, #164, `/make`, native and p-code, SP6)](the-drivelistbox-with-a-second-drive.md#the-drivelistbox-with-a-second-drive-when-change-is-raised-2026-12-07-164-make-native-and-p-code-sp6)
- [The order a DirListBox and a FileListBox list names in (2026-12-07, #164, `/make`, native and p-code, SP6)](the-order-a-dirlistbox-and-a-filelistbox-list-names-in.md#the-order-a-dirlistbox-and-a-filelistbox-list-names-in-2026-12-07-164-make-native-and-p-code-sp6)
- [What a FileListBox's Pattern and FileName take (2026-12-22, #8002, `/make`, native and p-code, SP6)](the-order-a-dirlistbox-and-a-filelistbox-list-names-in.md#what-a-filelistboxs-pattern-and-filename-take-2026-12-22-8002-make-native-and-p-code-sp6)
- [What VB6's designer saves for a Line (2026-11-21, #163, SP6)](the-line-control.md#what-vb6s-designer-saves-for-a-line-2026-11-21-163-sp6)
- [A Line's ends follow its container's current scale, whatever unit it was loaded in (2026-11-23, #5530, SP6)](the-line-control.md#a-lines-ends-follow-its-containers-current-scale-whatever-unit-it-was-loaded-in-2026-11-23-5530-sp6)
- [A Line's ends add its container's origin (2026-11-23, #5530, SP6)](the-line-control.md#a-lines-ends-add-its-containers-origin-2026-11-23-5530-sp6)
- [Which click in VB6's designer selects a Line (2026-11-30, #163, design-time, IDE, SP6)](the-line-control.md#which-click-in-vb6s-designer-selects-a-line-2026-11-30-163-design-time-ide-sp6)
- [Clicks past a Line's ends, at a slope of 1:2 and with a 3-pixel pen (2026-12-01, #163, design-time, IDE, SP6)](the-line-control.md#clicks-past-a-lines-ends-at-a-slope-of-12-and-with-a-3-pixel-pen-2026-12-01-163-design-time-ide-sp6)
- [A Line saved in a container with a User scale (2026-12-22, #7556, `/make`, native and p-code, SP6)](the-line-control.md#a-line-saved-in-a-container-with-a-user-scale-2026-12-22-7556-make-native-and-p-code-sp6)
- [A scale saved as 0, a UserControl's own surface, and what the IDE writes (2026-12-25, #7556, `/make`, native and p-code, and IDE, SP6)](the-line-control.md#a-scale-saved-as-0-a-usercontrols-own-surface-and-what-the-ide-writes-2026-12-25-7556-make-native-and-p-code-and-ide-sp6)
- [Controls placed in a ControlContainer UserControl are in twips, whatever its scale](the-line-control.md#controls-placed-in-a-controlcontainer-usercontrol-are-in-twips-whatever-its-scale)
- [On a form with its own scale, saved between whole pixels (2026-12-25, #8132, `/make`, native and p-code, SP6)](the-line-control.md#on-a-form-with-its-own-scale-saved-between-whole-pixels-2026-12-25-8132-make-native-and-p-code-sp6)
- [Sequential files (2026-10-17, #1145)](sequential-files.md#sequential-files-2026-10-17-1145)
- [What `Line Input #` and `Input #` can read into (2026-12-23, #7977, `/make`, native and p-code, SP6)](what-line-input-and-input-can-read-into.md#what-line-input--and-input--can-read-into-2026-12-23-7977-make-native-and-p-code-sp6)
- [The CommonDialog control (2026-10-17, #1084)](the-commondialog-control.md#the-commondialog-control-2026-10-17-1084)
- [A font's size, and the default font (2026-10-22, #910)](a-fonts-size-and-the-default-font.md#a-fonts-size-and-the-default-font-2026-10-22-910)
- [A Font's Name assigned at run time, on a form and a Label (2026-12-12, #6816, `/make`, native and p-code, SP6)](a-fonts-name-assigned-at-run-time.md#a-fonts-name-assigned-at-run-time-on-a-form-and-a-label-2026-12-12-6816-make-native-and-p-code-sp6)
- [A Font's Name: Name given a value that isn't a String (2026-12-14, #6873, `/make`, native and p-code, SP6)](a-fonts-name-assigned-at-run-time.md#name-given-a-value-that-isnt-a-string-2026-12-14-6873-make-native-and-p-code-sp6)
- [A font's FontSize, FontBold and the rest (2026-10-22, #1343, #915)](a-fonts-fontsize-fontbold-and-the-rest.md#a-fonts-fontsize-fontbold-and-the-rest-2026-10-22-1343-915)
- [Underline and Strikethrough are drawn, on every control that draws text (2026-11-19, #4971, SP6)](a-fonts-fontsize-fontbold-and-the-rest.md#underline-and-strikethrough-are-drawn-on-every-control-that-draws-text-2026-11-19-4971-sp6)
- [Command, and Left$ in a form's code (2026-10-17, #742)](command-and-left-in-a-forms-code.md#command-and-left-in-a-forms-code-2026-10-17-742)
- [A made program's command line, and the .vbp's Command32 (2026-12-07, #6391, SP6 native and p-code, and the IDE)](a-made-programs-command-line-and-the-vbps-command32.md#a-made-programs-command-line-and-the-vbps-command32-2026-12-07-6391-sp6-native-and-p-code-and-the-ide)
- [A TextBox's selection (2026-10-17, #1150)](a-textboxs-selection.md#a-textboxs-selection-2026-10-17-1150)
- [SelStart and SelLength past the end (2026-12-22, #8010, `/make`, native and p-code, SP6)](a-textboxs-selection.md#selstart-and-sellength-past-the-end-2026-12-22-8010-make-native-and-p-code-sp6)
- [A combo box's selection (2026-12-26, #9028, `/make`, native and p-code, SP6)](a-combo-boxs-selection.md#a-combo-boxs-selection-2026-12-26-9028-make-native-and-p-code-sp6)
- [What Change sees while somebody types (2026-12-26, #9038, #9028, `/make`, native and p-code, SP6)](what-change-sees-while-somebody-types.md#what-change-sees-while-somebody-types-2026-12-26-9038-9028-make-native-and-p-code-sp6)
- [The text that's there already (2026-12-26, #9038, `/make`, native and p-code, SP6)](what-change-sees-while-somebody-types.md#the-text-thats-there-already-2026-12-26-9038-make-native-and-p-code-sp6)
- [A form's WindowState (2026-10-17, #1152)](a-forms-windowstate.md#a-forms-windowstate-2026-10-17-1152)
- [File-number hashes and date literals (2026-10-17, #1146)](file-number-hashes-and-date-literals.md#file-number-hashes-and-date-literals-2026-10-17-1146)
- [Which number of a date literal is the month, an invalid day, and a year below 100 (2026-11-30, #5877, SP6)](file-number-hashes-and-date-literals.md#which-number-of-a-date-literal-is-the-month-an-invalid-day-and-a-year-below-100-2026-11-30-5877-sp6)
- [What each date literal means (2026-12-23, #7986, `/make`, native and p-code, SP6)](file-number-hashes-and-date-literals.md#what-each-date-literal-means-2026-12-23-7986-make-native-and-p-code-sp6)
- [Every shortened month, and two numbers that are a month and a year (2026-12-23, #7986, `/make`, native and p-code, SP6)](file-number-hashes-and-date-literals.md#every-shortened-month-and-two-numbers-that-are-a-month-and-a-year-2026-12-23-7986-make-native-and-p-code-sp6)
- [No literal takes a weekday (2026-12-23, #7986, `/make`, native and p-code, SP6)](file-number-hashes-and-date-literals.md#no-literal-takes-a-weekday-2026-12-23-7986-make-native-and-p-code-sp6)
- [The whole rule, from 615 literals (2026-12-23, #7986, `/make`, native and p-code, SP6)](file-number-hashes-and-date-literals.md#the-whole-rule-from-615-literals-2026-12-23-7986-make-native-and-p-code-sp6)
- [An invalid date literal in `#If` and `#ElseIf` (2026-11-30, #5877, SP6)](an-invalid-date-literal-in-if-and-elseif.md#an-invalid-date-literal-in-if-and-elseif-2026-11-30-5877-sp6)
- [Explained: a directive whose expression doesn't parse is an ordinary line (2026-11-30, #5884, SP6)](an-invalid-date-literal-in-if-and-elseif.md#explained-a-directive-whose-expression-doesnt-parse-is-an-ordinary-line-2026-11-30-5884-sp6)
- [Missing built-in objects and shadowing (#871, 2026-10-17)](missing-built-in-objects-and-shadowing.md#missing-built-in-objects-and-shadowing-871-2026-10-17)
- [Text Clipboard (#1156, 2026-10-17)](text-clipboard.md#text-clipboard-1156-2026-10-17)
- [A TextBox's MultiLine and ScrollBars (2026-10-22, #1340)](a-textboxs-multiline-and-scrollbars.md#a-textboxs-multiline-and-scrollbars-2026-10-22-1340)
- [Where VB6's save keeps a TextBox's Text, and the `.frx` record it writes (2026-11-28, #5843, IDE, SP6)](a-textboxs-multiline-and-scrollbars.md#where-vb6s-save-keeps-a-textboxs-text-and-the-frx-record-it-writes-2026-11-28-5843-ide-sp6)
- [Where a single-line text moves, and two text records in one `.frx` (2026-11-29, #5843, IDE, SP6)](a-textboxs-multiline-and-scrollbars.md#where-a-single-line-text-moves-and-two-text-records-in-one-frx-2026-11-29-5843-ide-sp6)
- [A single-line TextBox whose Text holds a line break, and a line break inside a quoted value (2026-12-09, #6683, IDE and /make, SP6)](a-textboxs-multiline-and-scrollbars.md#a-single-line-textbox-whose-text-holds-a-line-break-and-a-line-break-inside-a-quoted-value-2026-12-09-6683-ide-and-make-sp6)
- [A Caption, Tag, ToolTipText or ComboBox Text in the .frx (2026-12-10, #6687, IDE, SP6)](a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md#a-caption-tag-tooltiptext-or-combobox-text-in-the-frx-2026-12-10-6687-ide-sp6)
- [Other controls' captions, Tag, ToolTipText and ComboBox Text at 131 characters (2026-12-10, #6687, IDE, SP6)](a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md#other-controls-captions-tag-tooltiptext-and-combobox-text-at-131-characters-2026-12-10-6687-ide-sp6)
- [Text outside ASCII, a NUL and a menu's Caption in the .frx (2026-12-12, #6771, IDE and make, SP6)](a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md#text-outside-ascii-a-nul-and-a-menus-caption-in-the-frx-2026-12-12-6771-ide-and-make-sp6)
- [Text outside ASCII with a line break, and a menu's Caption past 235 bytes (2026-12-14, #6771, IDE and make, SP6)](a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md#text-outside-ascii-with-a-line-break-and-a-menus-caption-past-235-bytes-2026-12-14-6771-ide-and-make-sp6)
- [The in-box OCXs' strings in the .frx: read, saved and malformed (2026-12-22, #6731, `/make`, native and p-code, and IDE, SP6)](a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md#the-in-box-ocxs-strings-in-the-frx-read-saved-and-malformed-2026-12-22-6731-make-native-and-p-code-and-ide-sp6)
- [A TextBox's PasswordChar (2026-12-25, #8898, `/make`, native and p-code, SP6)](a-textboxs-passwordchar-alignment-and-borderstyle.md#a-textboxs-passwordchar-2026-12-25-8898-make-native-and-p-code-sp6)
- [A TextBox's Alignment and BorderStyle (2026-12-25, #8901, `/make`, native and p-code, SP6)](a-textboxs-passwordchar-alignment-and-borderstyle.md#a-textboxs-alignment-and-borderstyle-2026-12-25-8901-make-native-and-p-code-sp6)
- [A TextBox's MaxLength and Locked (2026-11-22, #5300, SP6)](a-textboxs-maxlength-and-locked.md#a-textboxs-maxlength-and-locked-2026-11-22-5300-sp6)
- [A TextBox's MaxLength: its range (2026-11-22, #5300, SP6)](a-textboxs-maxlength-and-locked.md#maxlengths-range-2026-11-22-5300-sp6)
- [The reset prompt: which edits raise it, and which windows it holds (2026-10-22, #1329)](the-reset-prompt-which-edits-raise-it-and-which-windows-it-holds.md#the-reset-prompt-which-edits-raise-it-and-which-windows-it-holds-2026-10-22-1329)
- [A form whose two names disagree (2026-10-22, #473)](a-form-whose-two-names-disagree.md#a-form-whose-two-names-disagree-2026-10-22-473)
- [A control block with no lines in it (2026-12-24, #8275)](a-control-block-with-no-lines.md#a-control-block-with-no-lines-in-it-2026-12-24-8275-make-native-and-p-code-sp6)
- [A quote inside a .frm string (2026-10-22, #218)](a-quote-inside-a-frm-string.md#a-quote-inside-a-frm-string-2026-10-22-218)
- [A property named twice, and a measurement VB6 can't set, in a .frm (2026-11-16, #4096, design-time, IDE, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm-2026-11-16-4096-design-time-ide-sp6)
- [More texts a .frm line can hold: the Single rule tested, TabIndex in hex and an unquoted Tag (2026-11-21, #4988, `/make`, SP6)](more-texts-a-frm-line-can-hold.md#more-texts-a-frm-line-can-hold-the-single-rule-tested-tabindex-in-hex-and-an-unquoted-tag-2026-11-21-4988-make-sp6)
- [A line that isn't a property, and a text whose quotes don't pair (2026-12-23, #7916, `/make`, p-code, SP6)](more-texts-a-frm-line-can-hold.md#a-line-that-isnt-a-property-and-a-text-whose-quotes-dont-pair-2026-12-23-7916-make-p-code-sp6)
- [Lower-case property names in a .frm, and a decimal comma by the build's locale (2026-12-22, #7596, #7644, SP6)](more-texts-a-frm-line-can-hold.md#lower-case-property-names-and-a-decimal-comma-by-the-builds-locale-2026-12-22-7596-7644-make-native-and-p-code-sp6)
- [A .frm's decimal comma, read by the build's locale (2026-12-22, #7644, SP6)](more-texts-a-frm-line-can-hold.md#a-decimal-comma-by-the-builds-locale-7644)
- [Lower-case names for the rest of an UpDown's block, and in four other controls' blocks (2026-12-22, #7701, SP6)](more-texts-a-frm-line-can-hold.md#lower-case-names-for-the-rest-of-an-updowns-block-and-in-four-other-controls-blocks-2026-12-22-7701-sp6)
- [A number that only starts well, on other properties, and an unquoted String (2026-12-23, #7893, `/make`, native and p-code, SP6, and the IDE)](more-texts-a-frm-line-can-hold.md#a-number-that-only-starts-well-on-other-properties-and-an-unquoted-string-2026-12-23-7893-make-native-and-p-code-sp6-and-the-ide)
- [Git's conflict marks in a form file (2026-12-25, #8613, `/make`, native and p-code, and IDE, SP6)](gits-conflict-marks-in-a-form-file.md#gits-conflict-marks-in-a-form-file-2026-12-25-8613-make-native-and-p-code-and-ide-sp6)
- [A `Width` or `Height` of `-5-` (2026-12-25, #7893, `/make`, native and p-code, SP6)](more-texts-a-frm-line-can-hold.md#a-width-or-height-of--5--2026-12-25-7893-make-native-and-p-code-sp6)
- [Which values a .frm line can hold, by the property's type (2026-11-19, #4317, `/make`, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#which-values-a-frm-line-can-hold-by-the-propertys-type-2026-11-19-4317-make-sp6)
- [A form file whose designer part isn't closed (2026-12-25, #8558, `/make`, SP6)](a-form-file-whose-designer-part-isnt-closed.md#a-form-file-whose-designer-part-isnt-closed-2026-12-25-8558-make-sp6)
- [An unreadable line before a readable one, or no readable line, in the IDE; and True, False, NaN and Infinity by type (2026-12-02, #4317, IDE and `/make`, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#an-unreadable-line-before-a-readable-one-or-no-readable-line-in-the-ide-and-true-false-nan-and-infinity-by-type-2026-12-02-4317-ide-and-make-sp6)
- [What Save File As writes for an unreadable line first, or no readable line (2026-12-02, #4317, IDE, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-save-file-as-writes-for-an-unreadable-line-first-or-no-readable-line-2026-12-02-4317-ide-sp6)
- [What an English VB6 saves for an enum value's comment in another language (2026-12-07, #6385, design-time, IDE, SP6)](an-enum-comment-in-another-language-on-save.md#what-an-english-vb6-saves-for-an-enum-values-comment-in-another-language-2026-12-07-6385-design-time-ide-sp6)
- [What an accepted text reads as, and more texts by type (2026-11-20, #4988, `/make`, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-an-accepted-text-reads-as-and-more-texts-by-type-2026-11-20-4988-make-sp6)
- [A fractional position in twips, and in a container that isn't twips (2026-11-21, #4988, `/make`, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-fractional-position-in-twips-and-in-a-container-that-isnt-twips-2026-11-21-4988-make-sp6)
- [What VB6's IDE saves for a fractional position (2026-11-30, #4988, IDE, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-vb6s-ide-saves-for-a-fractional-position-2026-11-30-4988-ide-sp6)
- [What VB6's IDE writes for a fractional value under a comma-decimal locale (2026-12-22, #7671, IDE, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-vb6s-ide-writes-for-a-fractional-value-under-a-comma-decimal-locale-2026-12-22-7671-ide-sp6)
- [A decimal comma on an MDI form, and in a UserControl's own properties (2026-12-22, #7768, `/make`, native and p-code, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-decimal-comma-on-an-mdi-form-and-in-a-usercontrols-own-properties-2026-12-22-7768-make-native-and-p-code-sp6)
- [What the Properties window does with a Left, Top, Width or Height out of range (2026-12-02, #5762, design-time, IDE, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-the-properties-window-does-with-a-left-top-width-or-height-out-of-range-2026-12-02-5762-design-time-ide-sp6)
- [A form's own Left, Top, Width and Height typed out of range (2026-12-07, #6140, design-time, IDE, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-forms-own-left-top-width-and-height-typed-out-of-range-2026-12-07-6140-design-time-ide-sp6)
- [A form's Width and Height typed out of range on a second screen size (2026-12-07, #6140, design-time, IDE, SP6)](a-forms-width-and-height-on-a-second-screen-size.md#a-forms-width-and-height-typed-out-of-range-on-a-second-screen-size-2026-12-07-6140-design-time-ide-sp6)
- [A form's Width and Height typed out of range when its ScaleMode is Pixel or User (2026-12-07, #6434, design-time, IDE, SP6)](a-forms-width-and-height-when-its-scalemode-is-pixel-or-user.md#a-forms-width-and-height-typed-out-of-range-when-its-scalemode-is-pixel-or-user-2026-12-07-6434-design-time-ide-sp6)
- [A control or a form with a size line left out (2026-12-03, #6152 and #6147, IDE, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-control-or-a-form-with-a-size-line-left-out-2026-12-03-6152-and-6147-ide-sp6)
- [Negative fractions, and fractions inside a container, on every scale (2026-12-22, #7707, `/make`, SP6)](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#negative-fractions-and-fractions-inside-a-container-on-every-scale-2026-12-22-7707-make-sp6)
- [A size line left out: more controls, list fonts and forms (2026-12-09, #6229, IDE, SP6)](a-size-line-left-out-more-controls-list-fonts-and-forms.md#a-size-line-left-out-more-controls-list-fonts-and-forms-2026-12-09-6229-ide-sp6)
- [What VB6's IDE saves for UserControls with size lines left out (2026-12-22, #6229, IDE and `/make`, SP6)](what-vb6s-ide-saves-for-usercontrols-with-size-lines-left-out.md#what-vb6s-ide-saves-for-usercontrols-with-size-lines-left-out-2026-12-22-6229-ide-and-make-sp6)
- [What a UserControl placement's saved extents follow (2026-12-22, #7684, IDE and `/make`, SP6)](what-vb6s-ide-saves-for-usercontrols-with-size-lines-left-out.md#what-a-usercontrol-placements-saved-extents-follow-2026-12-22-7684-ide-and-make-sp6)
- [The same by Save Project (2026-12-25, #7684, IDE, SP6)](what-vb6s-ide-saves-for-usercontrols-with-size-lines-left-out.md#the-same-by-save-project-2026-12-25-7684-ide-sp6)
- [A size line left out: controls on a pixel form and on a form with outer lines (2026-12-09, #6229, IDE, SP6)](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#a-size-line-left-out-controls-on-a-pixel-form-and-on-a-form-with-outer-lines-2026-12-09-6229-ide-sp6)
- [The outer-line form's rounding and bounds, a pixel form's ListBox in other fonts, and the file lists with one size line (2026-12-10, #6229, IDE, SP6)](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#the-outer-line-forms-rounding-and-bounds-a-pixel-forms-listbox-in-other-fonts-and-the-file-lists-with-one-size-line-2026-12-10-6229-ide-sp6)
- [The outer-line form with other form lines, and Save Project with it untouched (2026-12-10, #6229, #6711, IDE, SP6)](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#the-outer-line-form-with-other-form-lines-and-save-project-with-it-untouched-2026-12-10-6229-6711-ide-sp6)
- [The outer-line form in other frames, with a menu, and with ClientWidth alone (2026-12-10, #6736, IDE, SP6)](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#the-outer-line-form-in-other-frames-with-a-menu-and-with-clientwidth-alone-2026-12-10-6736-ide-sp6)
- [The outer-line form run in the IDE and as a made EXE: every frame, a menu, missing lines, bounds, scales and MDI children (2026-12-22, #6736, `/make`, native and p-code, and `/runexit`, SP6)](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#the-outer-line-form-run-in-the-ide-and-as-a-made-exe-every-frame-a-menu-missing-lines-bounds-scales-and-mdi-children-2026-12-22-6736-make-native-and-p-code-and-runexit-sp6)
- [What the designer saves for the other outer-line frames, and which way a saved client size rounds (2026-12-22, #6736, #7815, IDE and `/make`, SP6)](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#what-the-designer-saves-for-the-other-outer-line-frames-and-which-way-a-saved-client-size-rounds-2026-12-22-6736-7815-ide-and-make-sp6)
- [A size line refused, or left out on a UserControl, a Line or an MDI form (2026-12-22, #6229, IDE and `/make`, native and p-code, SP6)](a-size-line-refused-or-left-out-on-a-usercontrol-a-line-or-an-mdi-form.md#a-size-line-refused-or-left-out-on-a-usercontrol-a-line-or-an-mdi-form-2026-12-22-6229-ide-and-make-native-and-p-code-sp6)
- [A ListBox's narrowest width (2026-12-09, #6649, IDE and `/make`, SP6)](a-listboxs-narrowest-width.md#a-listboxs-narrowest-width-2026-12-09-6649-ide-and-make-sp6)
- [A ListBox's height with MultiSelect, and a Simple Combo's narrowest width (2026-12-22, #6665, `/make`, native and p-code, SP6)](a-listboxs-narrowest-width.md#a-listboxs-height-with-multiselect-and-a-simple-combos-narrowest-width-2026-12-22-6665-make-native-and-p-code-sp6)
- [How deep VB6 lets controls nest in a form (2026-11-30, #5942, `/make` and IDE, SP6)](how-deep-controls-nest-in-a-form.md#how-deep-vb6-lets-controls-nest-in-a-form-2026-11-30-5942-make-and-ide-sp6)
- [Past level 24 in other roots, and what a drop leaves behind (2026-12-01, #6016, `/make` and IDE, SP6)](how-deep-controls-nest-in-a-form.md#past-level-24-in-other-roots-and-what-a-drop-leaves-behind-2026-12-01-6016-make-and-ide-sp6)
- [ToolTipText: which controls have it (2026-10-23, #1403)](tooltiptext-which-controls-have-it.md#tooltiptext-which-controls-have-it-2026-10-23-1403)
- [Which files Save Project and Save Project Group write, with members untouched or open (2026-12-12, #6711, IDE, SP6)](which-files-save-project-and-save-project-group-write.md#which-files-save-project-and-save-project-group-write-with-members-untouched-or-open-2026-12-12-6711-ide-sp6)
- [Save As onto a file the project already uses (2026-12-25, #8584, IDE, SP6)](save-as-onto-a-file-the-project-already-uses.md#save-as-onto-a-file-the-project-already-uses-2026-12-25-8584-ide-sp6)
- [MaxButton and MDIChild, a project file with no Type or Startup, and sizes saved at another DPI (2026-12-12, #6859, #6863, IDE, SP6)](maxbutton-and-mdichild-a-missing-startup-and-sizes-saved-at-another-dpi.md#maxbutton-and-mdichild-a-project-file-with-no-type-or-startup-and-sizes-saved-at-another-dpi-2026-12-12-6859-6863-ide-sp6)
- [Where VB6 writes a RichTextBox's FileName, a StatusBar's MousePointer, Font and OLEDropMode, and a PictureBox's Visible (2026-12-12, #6860, #6861, #6862, IDE, SP6)](where-vb6-writes-a-richtextboxs-filename-a-statusbars-mousepointer-and-a-pictureboxs-visible.md#where-vb6-writes-a-richtextboxs-filename-a-statusbars-mousepointer-font-and-oledropmode-and-a-pictureboxs-visible-2026-12-12-6860-6861-6862-ide-sp6)
- [A StatusBar's MouseIcon and Enabled (2026-12-14, #6861, IDE, SP6)](where-vb6-writes-a-richtextboxs-filename-a-statusbars-mousepointer-and-a-pictureboxs-visible.md#a-statusbars-mouseicon-and-enabled-2026-12-14-6861-ide-sp6)
- [What Save Project As does to the paths in a project file (2026-10-22, #1406)](what-save-project-as-does-to-the-paths-in-a-project-file.md#what-save-project-as-does-to-the-paths-in-a-project-file-2026-10-22-1406)
- [VB6's Resource Editor: what a save writes, and when it can be used (2026-12-25, #2005, IDE, SP6)](vb6s-resource-editor.md#vb6s-resource-editor-what-a-save-writes-and-when-it-can-be-used-2026-12-25-2005-ide-sp6)
- [Where and how VB6 writes a project's description (2026-10-22, #42)](where-and-how-vb6-writes-a-projects-description.md#where-and-how-vb6-writes-a-projects-description-2026-10-22-42)
- [A control's Name and Index, at run time (2026-10-22, #1431)](a-controls-name-and-index-at-run-time.md#a-controls-name-and-index-at-run-time-2026-10-22-1431)
- [Each intrinsic control's members, from VB6.OLB (2026-11-21, #1433)](a-controls-name-and-index-at-run-time.md#each-intrinsic-controls-members-from-vb6olb-2026-11-21-1433)
- [Does a running control answer a name its list leaves out? (2026-11-23, #5443, SP6)](a-controls-name-and-index-at-run-time.md#does-a-running-control-answer-a-name-its-list-leaves-out-2026-11-23-5443-sp6)
- [A lone CR or LF in VB6 source (2026-10-22, #1020)](a-lone-cr-or-lf-in-vb6-source.md#a-lone-cr-or-lf-in-vb6-source-2026-10-22-1020)
- [The IDE's save of a form whose code ends its lines with a lone CR or LF (2026-12-12, #6858)](a-lone-cr-or-lf-in-vb6-source.md#the-ides-save-of-a-form-whose-code-ends-its-lines-with-a-lone-cr-or-lf-2026-12-12-6858)
- [A member indexed through its object, and a `?` line in the Immediate window (2026-10-22, #1386)](a-member-indexed-through-its-object-and-a--line-in-the-immediate-window.md#a-member-indexed-through-its-object-and-a--line-in-the-immediate-window-2026-10-22-1386)
- [Another module's Enum members, bare (2026-10-22, #889)](another-modules-enum-members-bare.md#another-modules-enum-members-bare-2026-10-22-889)
- [A String read as a Date (2026-10-22, #967, #800)](a-string-read-as-a-date.md#a-string-read-as-a-date-2026-10-22-967-800)
- [A Function's return, converted where it is assigned (2026-10-22, #1444)](a-functions-return-converted-where-it-is-assigned.md#a-functions-return-converted-where-it-is-assigned-2026-10-22-1444)
- [A store into a UDT field (2026-10-22, #221)](a-store-into-a-udt-field.md#a-store-into-a-udt-field-2026-10-22-221)
- [What parentheses give of an object (2026-12-24, #8155)](what-parentheses-give-of-an-object.md#what-parentheses-give-of-an-object-2026-12-24-8155)
- [The parameter decides too: a Variant's object goes to a ByVal one (2026-12-25, #8885)](what-parentheses-give-of-an-object.md#the-parameter-decides-too-a-variants-object-goes-to-a-byval-one-2026-12-25-8885)
- [An object in parentheses in nine more places: a Variant's goes on wherever it's taken by value (2026-12-25, #8155)](what-parentheses-give-of-an-object.md#an-object-in-parentheses-in-nine-more-places-a-variants-goes-on-wherever-its-taken-by-value-2026-12-25-8155)
- [A Function's own name in parentheses, and a late-bound ParamArray (2026-12-25, #8155)](what-parentheses-give-of-an-object.md#a-functions-own-name-in-parentheses-and-a-late-bound-paramarray-2026-12-25-8155)
- [A Variant's object in an operator, and given to a property, with and without parentheses (2026-12-26, #8155, SP6)](what-parentheses-give-of-an-object.md#a-variants-object-in-an-operator-and-given-to-a-property-with-and-without-parentheses-2026-12-26-8155-sp6)
- [A default member that needs an index, and a parameter declared as a class (2026-12-26, #174, #8155, SP6)](what-parentheses-give-of-an-object.md#a-default-member-that-needs-an-index-and-a-parameter-declared-as-a-class-2026-12-26-174-8155-sp6)
- [A control, a form or Me given to a ByRef parameter (2026-12-23, #8106)](a-control-given-to-a-byref-parameter.md#a-control-a-form-or-me-given-to-a-byref-parameter-2026-12-23-8106)
- [A UDT field passed ByRef (2026-10-22, #1451)](a-udt-field-passed-byref.md#a-udt-field-passed-byref-2026-10-22-1451)
- [An array field's element, an array of Types' field, and the With forms, passed ByRef (2026-12-14, #7037, `/make`, native and p-code, SP6)](a-udt-field-passed-byref.md#an-array-fields-element-an-array-of-types-field-and-the-with-forms-passed-byref-2026-12-14-7037-make-native-and-p-code-sp6)
- [A field of an array's element, passed ByRef, locks the array (2026-12-23, #7944, `/make`, native and p-code, SP6)](a-udt-field-passed-byref.md#a-field-of-an-arrays-element-passed-byref-locks-the-array-2026-12-23-7944-make-native-and-p-code-sp6)
- [A Type's array handed to a parameter, with and without empty parentheses, and the whole array replaced there (2026-12-26, #9014, `/make`, native and p-code, SP6)](a-udt-field-passed-byref.md#a-types-array-handed-to-a-parameter-with-and-without-empty-parentheses-2026-12-26-9014-make-native-and-p-code-sp6)
- [What a With holds (2026-12-24, #7944, `/make`, native and p-code, SP6)](what-a-with-holds.md#what-a-with-holds-2026-12-24-7944-make-native-and-p-code-sp6)
- [A With on a Variant (2026-12-26, #9065, `/make`, native and p-code, SP6)](what-a-with-holds.md#a-with-on-a-variant-2026-12-26-9065-make-native-and-p-code-sp6)
- [Erase of a fixed array that a call or a With is in (2026-12-24, #7944, `/make`, native and p-code, SP6)](what-a-with-holds.md#erase-of-a-fixed-array-that-a-call-or-a-with-is-in-2026-12-24-7944-make-native-and-p-code-sp6)
- [The order Erase lets go of a fixed array's objects in (2026-12-24, #7944, `/make`, native and p-code, SP6)](what-a-with-holds.md#the-order-erase-lets-go-of-a-fixed-arrays-objects-in-2026-12-24-7944-make-native-and-p-code-sp6)
- [An array element passed ByRef (2026-10-22, #1455)](an-array-element-passed-byref.md#an-array-element-passed-byref-2026-10-22-1455)
- [An element of an array inside a Variant, passed ByRef (2026-12-23, #8197, `/make`, native and p-code, SP6)](an-array-element-passed-byref.md#an-element-of-an-array-inside-a-variant-passed-byref-2026-12-23-8197-make-native-and-p-code-sp6)
- [Storing over an array that a Type's Variant field holds (2026-12-23, #8203, `/make`, native and p-code, SP6)](an-array-element-passed-byref.md#storing-over-an-array-that-a-types-variant-field-holds-2026-12-23-8203-make-native-and-p-code-sp6)
- [For Each locks its array (#1460)](for-each-locks-its-array.md#for-each-locks-its-array-1460)
- [Assigning to the array inside the loop (2026-12-23, #7998, `/make`, native and p-code, SP6)](for-each-locks-its-array.md#assigning-to-the-array-inside-the-loop-2026-12-23-7998-make-native-and-p-code-sp6)
- [What else is refused inside the loop, and how long it lasts (2026-12-23, #7998, `/make`, native and p-code, SP6)](for-each-locks-its-array.md#what-else-is-refused-inside-the-loop-and-how-long-it-lasts-2026-12-23-7998-make-native-and-p-code-sp6)
- [GoSub, Return, and On … GoTo and On … GoSub (2026-11-18, #4726)](gosub-return-and-on-goto.md#gosub-return-and-on--goto-and-on--gosub-2026-11-18-4726)
- [A selector beyond Integer, and Resume from a routine a handler called (2026-11-19, #4880)](gosub-return-and-on-goto.md#a-selector-beyond-integer-and-resume-from-a-routine-a-handler-called-2026-11-19-4880)
- [The References dialog's fixed rows (2026-10-22, #1026, design-time)](the-references-dialogs-fixed-rows.md#the-references-dialogs-fixed-rows-2026-10-22-1026-design-time)
- [The References dialog's Language line follows the library's LCID (2026-11-21, #1468, IDE, SP6)](the-references-dialogs-fixed-rows.md#the-references-dialogs-language-line-follows-the-librarys-lcid-2026-11-21-1468-ide-sp6)
- [A form's StartUpPosition when its file has no line (2026-10-13, #932)](a-forms-startupposition-when-its-file-has-no-line.md#a-forms-startupposition-when-its-file-has-no-line-2026-10-13-932)
- [A saved StartUpPosition out of range, and a client size under one pixel (2026-12-22, #7622, #7645, SP6)](a-forms-startupposition-when-its-file-has-no-line.md#a-saved-startupposition-out-of-range-and-a-client-size-under-one-pixel-2026-12-22-7622-7645-sp6)
- [A client size that rounds to no pixels, in every frame, beside outer lines, and on an MDI form, a UserControl and a PropertyPage (2026-12-22, #7783, `/make`, native and p-code, and `/runexit`, SP6)](a-forms-startupposition-when-its-file-has-no-line.md#a-client-size-that-rounds-to-no-pixels-in-every-frame-beside-outer-lines-and-on-an-mdi-form-a-usercontrol-and-a-propertypage-2026-12-22-7783-make-native-and-p-code-and-runexit-sp6)
- [A form's Attribute block, and a form without one (2026-10-22, #516, #931)](a-forms-attribute-block-and-a-form-without-one.md#a-forms-attribute-block-and-a-form-without-one-2026-10-22-516-931)
- [VB_Ext_KEY on a form survives VB6's save (2026-10-26, #1117, design-time)](vb-ext-key-on-a-form-survives-vb6s-save.md#vb_ext_key-on-a-form-survives-vb6s-save-2026-10-26-1117-design-time)
- [ReDim Preserve (2026-10-22, #1459)](redim-preserve.md#redim-preserve-2026-10-22-1459)
- [An array that a Variant holds may move its lower bound (2026-12-26, #8796, `/make`, native and p-code, SP6)](redim-preserve.md#an-array-that-a-variant-holds-may-move-its-lower-bound-2026-12-26-8796-make-native-and-p-code-sp6)
- [When `ReDim`, `ReDim Preserve` and `Erase` let go of an array's objects (2026-12-22, `/make`, native and p-code, SP6)](redim-preserve.md#when-redim-redim-preserve-and-erase-let-go-of-an-arrays-objects-2026-12-22-make-native-and-p-code-sp6)
- [A Type's Variant, and the order in two dimensions (2026-12-28, `/make`, p-code, SP6)](redim-preserve.md#a-types-variant-and-the-order-in-two-dimensions-2026-12-28-make-p-code-sp6)
- [The lower bound of an array in a Variant (2026-12-25, `/make`, native and p-code, SP6)](redim-preserve.md#the-lower-bound-of-an-array-in-a-variant-2026-12-25-make-native-and-p-code-sp6)
- [IIf and Choose (2026-10-22, #1461, #1464)](iif-and-choose.md#iif-and-choose-2026-10-22-1461-1464)
- [Where the Format commands put a control (2026-10-22, #929, design-time)](where-the-format-commands-put-a-control.md#where-the-format-commands-put-a-control-2026-10-22-929-design-time)
- [Named arguments (2026-10-22, #1465)](named-arguments.md#named-arguments-2026-10-22-1465)
- [The intrinsics #1465 left unmeasured, and the type library's names (2026-11-16, #4145)](named-arguments.md#the-intrinsics-1465-left-unmeasured-and-the-type-librarys-names-2026-11-16-4145)
- [DDB's names (2026-11-17, #2524)](named-arguments.md#ddbs-names-2026-11-17-2524)
- [The TabIndex a new or pasted control takes (2026-10-22, #925, design-time)](the-tabindex-a-new-or-pasted-control-takes.md#the-tabindex-a-new-or-pasted-control-takes-2026-10-22-925-design-time)
- [Renaming a control to a name in use, and pasting a copied control (2026-11-21, #1397, #1480, design-time, IDE, SP6)](the-tabindex-a-new-or-pasted-control-takes.md#renaming-a-control-to-a-name-in-use-and-pasting-a-copied-control-2026-11-21-1397-1480-design-time-ide-sp6)
- [Pasting a container whose OCX control's name is taken (2026-11-21, #1458, design-time, IDE, SP6)](the-tabindex-a-new-or-pasted-control-takes.md#pasting-a-container-whose-ocx-controls-name-is-taken-2026-11-21-1458-design-time-ide-sp6)
- [Mixed answers to the control-array questions (2026-11-21, #1458, design-time, IDE, SP6)](the-tabindex-a-new-or-pasted-control-takes.md#mixed-answers-to-the-control-array-questions-2026-11-21-1458-design-time-ide-sp6)
- [Where a paste lands with a control, several controls or nothing selected, and for a group, a Line and a cut (2026-12-01, #1480, design-time, IDE, SP6)](the-tabindex-a-new-or-pasted-control-takes.md#where-a-paste-lands-with-a-control-several-controls-or-nothing-selected-and-for-a-group-a-line-and-a-cut-2026-12-01-1480-design-time-ide-sp6)
- [Which pasted controls go to the back, and where a drawn one goes (2026-12-08, #6515, design-time, IDE, SP6)](which-pasted-controls-go-to-the-back.md#which-pasted-controls-go-to-the-back-and-where-a-drawn-one-goes-2026-12-08-6515-design-time-ide-sp6)
- [Drawing a control into a Frame or PictureBox (2026-10-26, #2039, design-time)](drawing-a-control-into-a-frame-or-picturebox.md#drawing-a-control-into-a-frame-or-picturebox-2026-10-26-2039-design-time)
- [Collection (2026-10-22, #1471)](collection.md#collection-2026-10-22-1471)
- [As New (2026-10-22 and 23, #435)](as-new.md#as-new-2026-10-22-and-23-435)
- [An `As New` array field keeps creating after an array is copied into it (2026-12-22, #7697, `/make`, native and p-code, SP6)](as-new.md#an-as-new-array-field-keeps-creating-after-an-array-is-copied-into-it-2026-12-22-7697-make-native-and-p-code-sp6)
- [`As New` on a variable's array after a whole-array copy (2026-12-22, #7697, `/make`, native and p-code, SP6)](as-new.md#as-new-on-a-variables-array-after-a-whole-array-copy-2026-12-22-7697-make-native-and-p-code-sp6)
- [Where VB6's designer puts a control's block (2026-10-23, #1481, design-time)](where-vb6s-designer-puts-a-controls-block.md#where-vb6s-designer-puts-a-controls-block-2026-10-23-1481-design-time)
- [A file that lists a windowless control first, saved by VB6's IDE (2026-11-17, #1517, IDE, SP6)](where-vb6s-designer-puts-a-controls-block.md#a-file-that-lists-a-windowless-control-first-saved-by-vb6s-ide-2026-11-17-1517-ide-sp6)
- [A Timer, ImageList or CommonDialog stays among the windowed controls when a Label moves after them (2026-12-08, #6536, design-time, IDE, SP6)](a-timer-imagelist-or-commondialog-among-windowed-controls.md#a-timer-imagelist-or-commondialog-stays-among-the-windowed-controls-when-a-label-moves-after-them-2026-12-08-6536-design-time-ide-sp6)
- [A control VB6 knows and HexIDE carries stacks with the rest (2026-10-23, #1498, design-time, IDE, release build)](a-control-vb6-knows-and-hexide-carries-stacks-with-the-rest.md#a-control-vb6-knows-and-hexide-carries-stacks-with-the-rest-2026-10-23-1498-design-time-ide-release-build)
- [Where VB6 puts a pasted OCX control: at the back (2026-12-08, #6515, design-time, IDE, SP6)](where-vb6-puts-a-pasted-ocx-control.md#where-vb6-puts-a-pasted-ocx-control-at-the-back-2026-12-08-6515-design-time-ide-sp6)
- [What a Delete, a cut and an Undo do to the TabIndexes, and where an undone control goes (2026-12-08, #6520, design-time, IDE, SP6)](what-a-delete-a-cut-and-an-undo-do-to-tabindexes.md#what-a-delete-a-cut-and-an-undo-do-to-the-tabindexes-and-where-an-undone-control-goes-2026-12-08-6520-design-time-ide-sp6)
- [Static (2026-10-23, #1491)](static.md#static-2026-10-23-1491)
- [A Let into an object variable (2026-10-23, #1493)](a-let-into-an-object-variable.md#a-let-into-an-object-variable-2026-10-23-1493)
- [An unset Function of an object type returns Nothing (2026-11-18, #4622, SP6)](a-let-into-an-object-variable.md#an-unset-function-of-an-object-type-returns-nothing-2026-11-18-4622-sp6)
- [A default member, by kind and by target (2026-11-18, #4694)](a-let-into-an-object-variable.md#a-default-member-by-kind-and-by-target-2026-11-18-4694)
- [A module property with no Let, whose Variant getter returns an object (2026-12-22, #7567, SP6)](a-let-into-an-object-variable.md#a-module-property-with-no-let-whose-variant-getter-returns-an-object-2026-12-22-7567-sp6)
- [An object on the right, an index, a getter with parameters, and a class's own getter (2026-12-22, #7692, SP6)](a-let-into-an-object-variable.md#an-object-on-the-right-an-index-a-getter-with-parameters-and-a-classs-own-getter-2026-12-22-7692-sp6)
- [A class's and a form's own Variant getter, with no Let, in every way of calling it (2026-12-22, #7692, `/make`, native and p-code, and IDE, SP6)](a-let-into-an-object-variable.md#a-classs-and-a-forms-own-variant-getter-with-no-let-in-every-way-of-calling-it-2026-12-22-7692-make-native-and-p-code-and-ide-sp6)
- [An object given to a Property Let, without Set (2026-12-25, #8946, SP6)](an-object-given-to-a-property-let.md#an-object-given-to-a-property-let-without-set-2026-12-25-8946-sp6)
- [A variable declared As Control (2026-11-19, #4864, SP6)](a-variable-declared-as-control.md#a-variable-declared-as-control-2026-11-19-4864-sp6)
- [Beyond a local, New StdFont, and For Each (2026-11-19, #4864, #4878)](a-variable-declared-as-control.md#beyond-a-local-new-stdfont-and-for-each-2026-11-19-4864-4878)
- [The size of a control added from the toolbox (2026-10-23, #1473, design-time, IDE, release build)](the-size-of-a-control-added-from-the-toolbox.md#the-size-of-a-control-added-from-the-toolbox-2026-10-23-1473-design-time-ide-release-build)
- [What the toolbox's tooltips read (2026-11-18, #2751, SP6, IDE)](the-size-of-a-control-added-from-the-toolbox.md#what-the-toolboxs-tooltips-read-2026-11-18-2751-sp6-ide)
- [An undeclared variable passed ByRef (2026-10-23, #1505)](an-undeclared-variable-passed-byref.md#an-undeclared-variable-passed-byref-2026-10-23-1505)
- [Chr, Asc, ChrW and AscW (2026-10-23, #1134)](chr-asc-chrw-and-ascw.md#chr-asc-chrw-and-ascw-2026-10-23-1134)
- [Chr and Asc under code page 932 (2026-11-21, #1509, SP6)](chr-asc-chrw-and-ascw.md#chr-and-asc-under-code-page-932-2026-11-21-1509-sp6)
- [Chr and Asc under code pages 936, 949 and 950 (2026-12-25, SP6)](chr-asc-chrw-and-ascw.md#chr-and-asc-under-code-pages-936-949-and-950-2026-12-25-sp6)
- [The name VB6's designer gives a new control (2026-10-23, #540, design-time, IDE, release build)](the-name-vb6s-designer-gives-a-new-control.md#the-name-vb6s-designer-gives-a-new-control-2026-10-23-540-design-time-ide-release-build)
- [Debug.Assert (2026-10-23, #1467)](debugassert.md#debugassert-2026-10-23-1467)
- [The Error Trapping option: where each setting breaks, and what F5 does from the break (2026-11-21, #1070, IDE, SP6)](the-error-trapping-option.md#the-error-trapping-option-where-each-setting-breaks-and-what-f5-does-from-the-break-2026-11-21-1070-ide-sp6)
- [Indexing a call's result (2026-10-23, #1476)](indexing-a-calls-result.md#indexing-a-calls-result-2026-10-23-1476)
- [What VB6's Add Form saves (2026-10-23, #1532, design-time, IDE, release build)](what-vb6s-add-form-saves.md#what-vb6s-add-form-saves-2026-10-23-1532-design-time-ide-release-build)
- [Add MDI Form, with and without an MDI form in the project (2026-12-22, #7565, design-time, IDE, SP6)](what-vb6s-add-form-saves.md#add-mdi-form-with-and-without-an-mdi-form-in-the-project-2026-12-22-7565-design-time-ide-sp6)
- [A form that declares both rectangles (2026-11-21, #21, IDE, SP6)](a-form-that-declares-both-rectangles.md#a-form-that-declares-both-rectangles-2026-11-21-21-ide-sp6)
- [What VB6's Properties window lists for a UserControl and a PropertyPage (2026-10-23, #1585, design-time, IDE)](what-vb6s-properties-window-lists-for-a-usercontrol-and-a-propertypage.md#what-vb6s-properties-window-lists-for-a-usercontrol-and-a-propertypage-2026-10-23-1585-design-time-ide)
- [Which property VB6's Properties window selects for a control of another type (2026-12-22, #7855, design-time, IDE, SP6)](which-property-is-selected-for-another-control.md#which-property-vb6s-properties-window-selects-for-a-control-of-another-type-2026-12-22-7855-design-time-ide-sp6)
- [What VB6's Properties window shows a position in (2026-10-23, #1636, design-time, IDE)](what-vb6s-properties-window-shows-a-position-in.md#what-vb6s-properties-window-shows-a-position-in-2026-10-23-1636-design-time-ide)
- [The designer's arrow keys, and the toolbar's position readout (2026-11-21, #6, #1641, design-time, IDE, SP6)](what-vb6s-properties-window-shows-a-position-in.md#the-designers-arrow-keys-and-the-toolbars-position-readout-2026-11-21-6-1641-design-time-ide-sp6)
- [Ctrl+arrow and Shift+arrow with Align Controls to Grid on and off, on a selection, a Frame and a Line (2026-12-01, #6, design-time, IDE, SP6)](what-vb6s-properties-window-shows-a-position-in.md#ctrlarrow-and-shiftarrow-with-align-controls-to-grid-on-and-off-on-a-selection-a-frame-and-a-line-2026-12-01-6-design-time-ide-sp6)
- [Ctrl+arrow and Shift+arrow from a position between pixels (2026-12-01, #6, design-time, IDE, SP6)](what-vb6s-properties-window-shows-a-position-in.md#ctrlarrow-and-shiftarrow-from-a-position-between-pixels-2026-12-01-6-design-time-ide-sp6)
- [Which control a plain arrow key selects (2026-12-01, #6057, design-time, IDE, SP6)](what-vb6s-properties-window-shows-a-position-in.md#which-control-a-plain-arrow-key-selects-2026-12-01-6057-design-time-ide-sp6)
- [What the Properties window's object box lists, and in what order (2026-11-18, #1520, design-time, IDE, SP6)](what-the-properties-windows-object-box-lists.md#what-the-properties-windows-object-box-lists-and-in-what-order-2026-11-18-1520-design-time-ide-sp6)
- [Which property the Properties window marks, and what F7 opens from the Project window (2026-12-22, #7844, #7855, design-time, IDE, SP6)](which-property-the-properties-window-marks.md#which-property-the-properties-window-marks-and-what-f7-opens-from-the-project-window-2026-12-22-7844-7855-design-time-ide-sp6)
- [A UserControl's and a PropertyPage's own events (2026-10-24, #1632, design-time, IDE, release build and SP6)](a-usercontrols-and-a-propertypages-own-events.md#a-usercontrols-and-a-propertypages-own-events-2026-10-24-1632-design-time-ide-release-build-and-sp6)
- [A PropertyPage's VB_Exposed, saved without an edit (2026-11-21, #1661, design-time, IDE, SP6)](a-usercontrols-and-a-propertypages-own-events.md#a-propertypages-vb_exposed-saved-without-an-edit-2026-11-21-1661-design-time-ide-sp6)
- [An MDIForm's root in the code window, and its Properties window (2026-11-30, #5887, design-time, IDE, SP6)](a-usercontrols-and-a-propertypages-own-events.md#an-mdiforms-root-in-the-code-window-and-its-properties-window-2026-11-30-5887-design-time-ide-sp6)
- [The procedure a designer double-click writes for each control (2026-11-17, #4411, design-time, IDE, SP6)](the-procedure-a-designer-double-click-writes-for-each-control.md#the-procedure-a-designer-double-click-writes-for-each-control-2026-11-17-4411-design-time-ide-sp6)
- [What choosing an object in the code window's Object box writes (2026-12-03, #6261, design-time, IDE, SP6)](the-procedure-a-designer-double-click-writes-for-each-control.md#what-choosing-an-object-in-the-code-windows-object-box-writes-2026-12-03-6261-design-time-ide-sp6)
- [What the code window counts as an object's event procedure (2026-12-03, #6297, #6284, design-time, IDE, SP6)](the-procedure-a-designer-double-click-writes-for-each-control.md#what-the-code-window-counts-as-an-objects-event-procedure-2026-12-03-6297-6284-design-time-ide-sp6)
- [Down and Up in the code window's closed Object and Procedure boxes (2026-12-03, #6298, design-time, IDE, SP6)](the-procedure-a-designer-double-click-writes-for-each-control.md#down-and-up-in-the-code-windows-closed-object-and-procedure-boxes-2026-12-03-6298-design-time-ide-sp6)
- [The Object box's order, a new stub after comments, and a designer double-click beside a longer name (2026-12-04, #6321, #6320, #6297, design-time, IDE, SP6)](the-procedure-a-designer-double-click-writes-for-each-control.md#the-object-boxs-order-a-new-stub-after-comments-and-a-designer-double-click-beside-a-longer-name-2026-12-04-6321-6320-6297-design-time-ide-sp6)
- [Where a new event procedure goes (2026-12-04, #6320, design-time, IDE, SP6)](the-procedure-a-designer-double-click-writes-for-each-control.md#where-a-new-event-procedure-goes-2026-12-04-6320-design-time-ide-sp6)
- [Where a double-click on a form goes when it has code already (2026-12-24, #8356, design-time, IDE, SP6)](the-procedure-a-designer-double-click-writes-for-each-control.md#where-a-double-click-on-a-form-goes-when-it-has-code-already-2026-12-24-8356-design-time-ide-sp6)
- [A form's Procedure box: its events, in order, and the procedure each writes (2026-12-04, #6341, design-time, IDE, SP6)](a-forms-procedure-box.md#a-forms-procedure-box-its-events-in-order-and-the-procedure-each-writes-2026-12-04-6341-design-time-ide-sp6)
- [The mouse wheel over the code window's Object and Procedure boxes (2026-12-07, #6298, design-time, IDE, SP6)](code-window-boxes-wheel-and-other-roots.md#the-mouse-wheel-over-the-code-windows-object-and-procedure-boxes-2026-12-07-6298-design-time-ide-sp6)
- [Choosing an array element with a handler, an ActiveX control, or an object in a UserControl's or MDIForm's code window (2026-12-07, #6261, design-time, IDE, SP6)](code-window-boxes-wheel-and-other-roots.md#choosing-an-array-element-with-a-handler-an-activex-control-or-an-object-in-a-usercontrols-or-mdiforms-code-window-2026-12-07-6261-design-time-ide-sp6)
- [An MDIForm's events and the procedures they write (2026-12-07, #6261, design-time, IDE, SP6)](an-mdiforms-events-and-the-procedures-they-write.md#an-mdiforms-events-and-the-procedures-they-write-2026-12-07-6261-design-time-ide-sp6)
- [An MDI form and its child at run time (2026-12-08, #5313, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#an-mdi-form-and-its-child-at-run-time-2026-12-08-5313-make-native-and-p-code-sp6)
- [Two MDI children: activation, minimising, maximising and the close box (2026-12-14, #5313, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#two-mdi-children-activation-minimising-maximising-and-the-close-box-2026-12-14-5313-make-native-and-p-code-sp6)
- [A child as the startup object, AutoShowChildren False, and a child loaded under a hidden MDI form (2026-12-15, #5313, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#a-child-as-the-startup-object-autoshowchildren-false-and-a-child-loaded-under-a-hidden-mdi-form-2026-12-15-5313-make-native-and-p-code-sp6)
- [Hiding one of several children, `Visible`, and a minimized child: which child is activated, and the events (2026-12-22, #7256, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#hiding-one-of-several-children-visible-and-a-minimized-child-which-child-is-activated-and-the-events-2026-12-22-7256-make-native-and-p-code-sp6)
- [What a child may do in its own events, a minimized neighbour, and an unload (2026-12-22, #7744, #7748, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#what-a-child-may-do-in-its-own-events-a-minimized-neighbour-and-an-unload-2026-12-22-7744-7748-make-native-and-p-code-sp6)
- [A child's place, size and state (2026-12-22, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#a-childs-place-size-and-state-2026-12-22-make-native-and-p-code-sp6)
- [`Arrange` (2026-12-22, `/make`, native and p-code, SP6) on an MDI form](an-mdi-form-and-its-child-at-run-time.md#arrange-2026-12-22-make-native-and-p-code-sp6)
- [A child that cancels the MDI form's unload (2026-12-22, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#a-child-that-cancels-the-mdi-forms-unload-2026-12-22-make-native-and-p-code-sp6)
- [Move on a child with odd or bad arguments (2026-12-23, #7839, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#move-on-a-child-with-odd-or-bad-arguments-2026-12-23-7839-make-native-and-p-code-sp6)
- [An MDI child of each BorderStyle, sized from code (2026-12-23, #7839, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#an-mdi-child-of-each-borderstyle-sized-from-code-2026-12-23-7839-make-native-and-p-code-sp6)
- [Tab in a child of an MDI form (2026-12-28, #9142, `/make`, native, SP6)](an-mdi-form-and-its-child-at-run-time.md#tab-in-a-child-2026-12-28-9142-make-native-sp6)
- [A child's later `Resize`, and an unload beside a minimized child (2026-12-25, #7744, `/make`, native and p-code, SP6)](an-mdi-form-and-its-child-at-run-time.md#a-childs-later-resize-and-an-unload-beside-a-minimized-child-2026-12-25-7744-make-native-and-p-code-sp6)
- [Which of a Form's members an MDI form has (2026-12-09, #6590, `/make`, native and p-code, SP6)](which-of-a-forms-members-an-mdi-form-has.md#which-of-a-forms-members-an-mdi-form-has-2026-12-09-6590-make-native-and-p-code-sp6)
- [Early-bound Scale, Set Font, drawing and ScaleHeight on an MDI form (2026-12-12, #6734, `/make`, native and p-code, SP6)](which-of-a-forms-members-an-mdi-form-has.md#early-bound-scale-set-font-drawing-and-scaleheight-on-an-mdi-form-2026-12-12-6734-make-native-and-p-code-sp6)
- [An MDI form with a menu and three aligned PictureBoxes (2026-12-14, #5313, `/make`, native and p-code, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#an-mdi-form-with-a-menu-and-three-aligned-pictureboxes-2026-12-14-5313-make-native-and-p-code-sp6)
- [Three aligned PictureBoxes on an ordinary form (2026-12-15, #7126, `/make`, native and p-code, SP6)](aligned-pictureboxes-on-an-ordinary-form.md#three-aligned-pictureboxes-on-an-ordinary-form-2026-12-15-7126-make-native-and-p-code-sp6)
- [More aligned shapes on an ordinary form: a right box, several on one edge, hidden at load, Form_Load, 387, a Toolbar, StatusBar and UserControl (2026-12-15, #7168)](aligned-pictureboxes-on-an-ordinary-form.md#more-aligned-shapes-on-an-ordinary-form-2026-12-15-7168)
- [An MDI form's Resize order, ScrollBars False, a Toolbar and a StatusBar (2026-12-15, #5313, #7168)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#the-resize-order-scrollbars-false-a-toolbar-and-a-statusbar-2026-12-15-5313-7168)
- [An MDI form's Toolbar or StatusBar alone on its edge, and each shown again beside a PictureBox (2026-12-15, #5313, #7168)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#a-toolbar-or-statusbar-alone-on-its-edge-and-each-shown-again-beside-a-picturebox-2026-12-15-5313-7168)
- [An MDI form's controls inside an aligned PictureBox and focus between them and a child, several controls on one edge, and the WindowList menu (2026-12-16, #5313, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#controls-inside-an-aligned-picturebox-several-controls-on-one-edge-and-the-windowlist-menu-2026-12-16-5313-make-native-and-p-code-sp6)
- [An MDI form's Toolbars and StatusBars on every edge, their geometry at run time, and a re-show that no reading fits (2026-12-17, #5313, #7210, #7168, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#toolbars-and-statusbars-on-every-edge-their-geometry-at-run-time-and-a-re-show-that-no-reading-fits-2026-12-17-5313-7210-7168-make-native-and-p-code-sp6)
- [A PictureBox on an MDI form's right edge (2026-12-22, #7495, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#a-picturebox-on-the-right-edge-2026-12-22-7495-make-native-and-p-code-sp6)
- [An MDI form resized with aligned PictureBoxes, a size assigned in its first Resize or its Load, and two boxes on a side (2026-12-22, #7725, `/make`, native and p-code, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#an-mdi-form-resized-with-aligned-pictureboxes-a-size-assigned-in-its-first-resize-or-its-load-and-two-boxes-on-a-side-2026-12-22-7725-make-native-and-p-code-sp6)
- [A Timer, a CommonDialog or an ImageList on the MDI form changes nothing (2026-12-22, #7725, `/make`, native and p-code, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#a-timer-a-commondialog-or-an-imagelist-on-the-mdi-form-changes-nothing-2026-12-22-7725-make-native-and-p-code-sp6)
- [Window states at the same size, sizes below zero, `AutoSize` and `ZOrder` with a box on a side (2026-12-24, #7725, `/make`, native and p-code, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#window-states-at-the-same-size-sizes-below-zero-autosize-and-zorder-with-a-box-on-a-side-2026-12-24-7725-make-native-and-p-code-sp6)
- [A Toolbar on an MDI form's left or right edge (2026-12-22, #7432, `/make`, native and p-code, SP6)](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#a-toolbar-on-an-mdi-forms-left-or-right-edge-2026-12-22-7432-make-native-and-p-code-sp6)
- [A hidden right box on an ordinary form while the form changes size (2026-12-17, #7168, `/make`, native and p-code, SP6)](aligned-pictureboxes-on-an-ordinary-form.md#a-hidden-right-box-while-the-form-changes-size-2026-12-17-7168-make-native-and-p-code-sp6)
- [The form's name from `Sub Main`: `Cls` and the drawing statements (2026-12-12, #6734, `/make`, native and p-code, SP6)](which-of-a-forms-members-an-mdi-form-has.md#the-forms-name-from-sub-main-cls-and-the-drawing-statements-2026-12-12-6734-make-native-and-p-code-sp6)
- [Late-bound Print on a plain form draws what early-bound Print draws (2026-12-12, #6632, `/make`, native and p-code, SP6)](which-of-a-forms-members-an-mdi-form-has.md#late-bound-print-on-a-plain-form-draws-what-early-bound-print-draws-2026-12-12-6632-make-native-and-p-code-sp6)
- [A ListView's Procedure box, the procedures it writes, and what a double-click writes (2026-12-07, #6261, design-time, IDE, SP6)](a-listviews-procedure-box-and-the-procedures-it-writes.md#a-listviews-procedure-box-the-procedures-it-writes-and-what-a-double-click-writes-2026-12-07-6261-design-time-ide-sp6)
- [A ListView's ItemClick handler declared without ByVal (2026-12-07, #6457, IDE and `/make`, SP6)](a-listview-handler-declared-without-byval.md#a-listviews-itemclick-handler-declared-without-byval-2026-12-07-6457-ide-and-make-sp6)
- [A PropertyPage's code window: its Object box, and what choosing an object writes (2026-12-07, #6261, design-time, IDE, SP6)](a-propertypages-code-window-object-box.md#a-propertypages-code-window-its-object-box-and-what-choosing-an-object-writes-2026-12-07-6261-design-time-ide-sp6)
- [The Object box after a control is added or deleted while the code window is open (2026-12-07, #6406, design-time, IDE, SP6)](the-object-box-after-a-control-is-added-or-deleted.md#the-object-box-after-a-control-is-added-or-deleted-while-the-code-window-is-open-2026-12-07-6406-design-time-ide-sp6)
- [The Procedure box's entries for a property's accessors (2026-11-18, #4783, design-time, IDE, SP6)](the-procedure-boxs-entries-for-a-propertys-accessors.md#the-procedure-boxs-entries-for-a-propertys-accessors-2026-11-18-4783-design-time-ide-sp6)
- [The code window's Object and Procedure boxes follow the caret (2026-11-21, #936, design-time, IDE, SP6)](the-object-and-procedure-boxes-follow-the-caret.md#the-code-windows-object-and-procedure-boxes-follow-the-caret-2026-11-21-936-design-time-ide-sp6)
- [Loading an element of a UserControl array (2026-11-16, #4337, SP6)](loading-an-element-of-a-usercontrol-array.md#loading-an-element-of-a-usercontrol-array-2026-11-16-4337-sp6)
- [Unloading an element on its own (2026-12-22, #7560, SP6)](loading-an-element-of-a-usercontrol-array.md#unloading-an-element-on-its-own-2026-12-22-7560-sp6)
- [An element shown and unloaded before its form shows (2026-12-22, #7710, SP6)](loading-an-element-of-a-usercontrol-array.md#an-element-shown-and-unloaded-before-its-form-shows-2026-12-22-7710-sp6)
- [An element unloaded from another's Show, Hide or Terminate (2026-12-22, #7760, SP6)](loading-an-element-of-a-usercontrol-array.md#an-element-unloaded-from-anothers-show-hide-or-terminate-2026-12-22-7760-sp6)
- [A UserControl inside a loaded element: its Show and Hide (2026-12-22, #7761, SP6)](loading-an-element-of-a-usercontrol-array.md#a-usercontrol-inside-a-loaded-element-its-show-and-hide-2026-12-22-7761-sp6)
- [A form using a project UserControl's own members and events (2026-12-08, #6555, #6556, SP6)](a-form-using-a-project-usercontrols-own-members-and-events.md#a-form-using-a-project-usercontrols-own-members-and-events-2026-12-08-6555-6556-sp6)
- [A project UserControl inside another, and its events (2026-12-09, #6584, `/make`, native and p-code, SP6)](a-usercontrol-inside-another-and-its-events.md#a-project-usercontrol-inside-another-and-its-events-2026-12-09-6584-make-native-and-p-code-sp6)
- [How deep project UserControls can nest across files, and how many controls they can make (2026-12-25, #7570, `/make` and IDE, SP6)](a-usercontrol-inside-another-and-its-events.md#how-deep-project-usercontrols-can-nest-across-files-and-how-many-controls-they-can-make-2026-12-25-7570-make-and-ide-sp6)
- [A UserControl's Extender read from inside it, and the order of its first events (2026-12-12, #6701, #6685, `/make`, native and p-code, SP6)](a-usercontrols-extender-read-from-inside-it.md#a-usercontrols-extender-read-from-inside-it-and-the-order-of-its-first-events-2026-12-12-6701-6685-make-native-and-p-code-sp6)
- [More of the extender, and what `Load` reads from the template (runs 3 to 5, 2026-12-12, #6701, #6800)](a-usercontrols-extender-read-from-inside-it.md#more-of-the-extender-and-what-load-reads-from-the-template-runs-3-to-5-2026-12-12-6701-6800)
- [InitProperties, Enabled beside the control's own, and the extender's other members (2026-12-14, #6899, `/make`, native and p-code, SP6)](a-usercontrols-extender-read-from-inside-it.md#initproperties-enabled-beside-the-controls-own-and-the-extenders-other-members-2026-12-14-6899-make-native-and-p-code-sp6)
- [Methods with their arguments, a control array element, and Resize (2026-12-22, #6899, `/make`, native and p-code, SP6)](a-usercontrols-extender-read-from-inside-it.md#methods-with-their-arguments-a-control-array-element-and-resize-2026-12-22-6899-make-native-and-p-code-sp6)
- [When `UserControl_Hide` and `UserControl_Show` run as `Visible` changes (2026-12-22, #6899, `/make`, native and p-code, SP6)](a-usercontrols-extender-read-from-inside-it.md#when-usercontrol_hide-and-usercontrol_show-run-as-visible-changes-2026-12-22-6899-make-native-and-p-code-sp6)
- [What a UserControl's WriteProperties hands to `Load` (2026-12-12, #6848, `/make`, native and p-code, SP6)](what-a-usercontrols-writeproperties-hands-to-load.md#what-a-usercontrols-writeproperties-hands-to-load-2026-12-12-6848-make-native-and-p-code-sp6)
- [The new element gets a copy of each object (2026-12-12, #6848, `/make`, native and p-code, SP6)](what-a-usercontrols-writeproperties-hands-to-load.md#the-new-element-gets-a-copy-of-each-object-2026-12-12-6848-make-native-and-p-code-sp6)
- [Write # and Input # (2026-10-23, #1521)](write--and-input.md#write--and-input--2026-10-23-1521)
- [Make Project Group (2026-10-23, #746, design-time, IDE, release build)](make-project-group.md#make-project-group-2026-10-23-746-design-time-ide-release-build)
- [What Make Project Group's Build writes (2026-11-21, #1515, IDE, SP6)](make-project-group.md#what-make-project-groups-build-writes-2026-11-21-1515-ide-sp6)
- [A project group's file, as VB6 writes it (2026-11-14, #579, design-time, IDE, SP6)](a-project-groups-file-as-vb6-writes-it.md#a-project-groups-file-as-vb6-writes-it-2026-11-14-579-design-time-ide-sp6)
- [A project group naming a file that isn't a .vbp (2026-11-16, #4051, design-time, IDE, SP6)](a-project-group-naming-a-file-that-isnt-a-vbp.md#a-project-group-naming-a-file-that-isnt-a-vbp-2026-11-16-4051-design-time-ide-sp6)
- [Which lines a .vbg and a .vbp can hold, through /make (2026-11-21, #2757, `/make`, SP6)](a-project-group-naming-a-file-that-isnt-a-vbp.md#which-lines-a-vbg-and-a-vbp-can-hold-through-make-2026-11-21-2757-make-sp6)
- [What VB6's Save Project writes back for a .vbp with a [HexIDE] section (2026-12-14, #6812, IDE, SP6)](a-project-group-naming-a-file-that-isnt-a-vbp.md#what-vb6s-save-project-writes-back-for-a-vbp-with-a-hexide-section-2026-12-14-6812-ide-sp6)
- [A module shared by two projects in a group (2026-11-21, #2756, design-time, IDE, SP6)](a-module-shared-by-two-projects-in-a-group.md#a-module-shared-by-two-projects-in-a-group-2026-11-21-2756-design-time-ide-sp6)
- [A project's reference to another project of its group (2026-11-19, #4899, design-time and run, IDE, SP6)](a-projects-reference-to-another-project-of-its-group.md#a-projects-reference-to-another-project-of-its-group-2026-11-19-4899-design-time-and-run-ide-sp6)
- [A file shared by two projects of a group (2026-11-21, #2756, IDE, SP6)](a-file-shared-by-two-projects-of-a-group.md#a-file-shared-by-two-projects-of-a-group-2026-11-21-2756-ide-sp6)
- [How a running form stacks its controls (2026-10-23, #1497, IDE, release build)](how-a-running-form-stacks-its-controls.md#how-a-running-form-stacks-its-controls-2026-10-23-1497-ide-release-build)
- [Carried controls in a Frame, and project UserControls (2026-12-22, #7536, SP6)](how-a-running-form-stacks-its-controls.md#carried-controls-in-a-frame-and-project-usercontrols-2026-12-22-7536-make-native-and-p-code-sp6)
- [Too few arguments to an intrinsic (2026-10-23, #1512)](too-few-arguments-to-an-intrinsic.md#too-few-arguments-to-an-intrinsic-2026-10-23-1512)
- [Print # and the ANSI best fit (2026-10-23, #1511)](print--and-the-ansi-best-fit.md#print--and-the-ansi-best-fit-2026-10-23-1511)
- [PaintPicture, and what a form's and a PictureBox's Image is (2026-12-25, #992, `/make`, native and p-code, SP6, Windows 10)](paintpicture-and-image.md)
- [A form's own Picture (2026-12-25, #8883, `/make`, native and p-code, SP6, Windows 10)](paintpicture-and-image.md#a-forms-own-picture-2026-12-25-8883-make-native-and-p-code-sp6-windows-10)
- [On a UserControl it's the same as on a PictureBox (2026-12-25, #5515, `/make`, native and p-code, SP6, Windows 10)](paintpicture-and-image.md#on-a-usercontrol-its-the-same-as-on-a-picturebox-2026-12-25-5515-make-native-and-p-code-sp6-windows-10)
- [Print on a form and a PictureBox: zones, columns, CurrentX and CurrentY, TextWidth and TextHeight (2026-11-21, #989, SP6)](print-on-a-form-zones-columns-currentx-and-textwidth.md)
- [Print on a form, second sitting: columns, scales, mixed fonts and where the ink lands (2026-12-25, #989, `/make`, native and p-code, SP6, Windows 10)](print-on-a-form-zones-columns-currentx-and-textwidth.md#print-on-a-form-second-sitting-columns-scales-mixed-fonts-and-where-the-ink-lands-2026-12-25-989-make-native-and-p-code-sp6-windows-10)
- [Print on a form, third sitting: 3,120 random cases, `Cls` after a scale, and the function Windows measures with (2026-12-26, #989, `/make`, native code, SP6, Windows 10 and Server 2025)](print-on-a-form-zones-columns-currentx-and-textwidth.md#print-on-a-form-third-sitting-3120-random-cases-cls-after-a-scale-and-the-function-windows-measures-with-2026-12-26-989-make-native-code-sp6-windows-10-and-server-2025)
- [CVar (2026-10-23, #1466)](cvar.md#cvar-2026-10-23-1466)
- [Filesystem (#1561) — vb6.exe 6.00.8176 (original release), MSVBVM60 6.00.9848 (SP6-level)](filesystem.md#filesystem-1561--vb6exe-6008176-original-release-msvbvm60-6009848-sp6-level)
- [Kill given a folder and no name (2026-12-23, #7956, `/make`, native and p-code, SP6)](filesystem.md#kill-given-a-folder-and-no-name-2026-12-23-7956-make-native-and-p-code-sp6)
- [Every pattern, through Kill and Dir (2026-12-23, #7971, #8019, `/make`, native and p-code, SP6)](filesystem.md#every-pattern-through-kill-and-dir-2026-12-23-7971-8019-make-native-and-p-code-sp6)
- [Null, and a copy's date (2026-12-23, #8005, `/make`, native and p-code, SP6)](filesystem.md#null-and-a-copys-date-2026-12-23-8005-make-native-and-p-code-sp6)
- [A folder with a slash and no name, and Empty (2026-12-23, #8005, `/make`, native and p-code, SP6)](filesystem.md#a-folder-with-a-slash-and-no-name-and-empty-2026-12-23-8005-make-native-and-p-code-sp6)
- [At the edges: closed folders, a NUL in the path, files of 2 GB, empty names (2026-12-28, `/make`, p-code, SP6)](filesystem.md#at-the-edges-closed-folders-a-nul-in-the-path-files-of-2-gb-empty-names-2026-12-28-make-p-code-sp6)
- [What ZOrder does at run time (2026-10-23, #1503, p-code, IDE, release build)](what-zorder-does-at-run-time.md#what-zorder-does-at-run-time-2026-10-23-1503-p-code-ide-release-build)
- [ZOrder in a loaded element's own Resize (2026-12-22, #7641, SP6)](what-zorder-does-at-run-time.md#zorder-in-a-loaded-elements-own-resize-2026-12-22-7641-make-native-and-p-code-sp6)
- [An OLE container between a Label and a CommandButton (2026-12-23, #7943, the IDE and F5, SP6)](what-zorder-does-at-run-time.md#an-ole-container-between-a-label-and-a-commandbutton-2026-12-23-7943-the-ide-and-f5-sp6)
- [A form's Controls collection, and TypeOf on a control (2026-10-23, #1060)](a-forms-controls-collection-and-typeof-on-a-control.md#a-forms-controls-collection-and-typeof-on-a-control-2026-10-23-1060)
- [GotFocus and LostFocus on each control, and Enabled saved False (2026-10-23, #1101)](gotfocus-and-lostfocus-on-each-control-and-enabled-saved-false.md#gotfocus-and-lostfocus-on-each-control-and-enabled-saved-false-2026-10-23-1101)
- [Tab and the arrow keys among option buttons (2026-10-23, #1583)](tab-and-the-arrow-keys-among-option-buttons.md#tab-and-the-arrow-keys-among-option-buttons-2026-10-23-1583)
- [`Value = False` takes an option button off the Tab key (2026-12-25, #8226, `/make`, native and p-code, SP6)](tab-and-the-arrow-keys-among-option-buttons.md#value--false-takes-an-option-button-off-the-tab-key-2026-12-25-8226-make-native-and-p-code-sp6)
- [Where the arrow keys go from a button (2026-10-23, #1625)](where-the-arrow-keys-go-from-a-button.md#where-the-arrow-keys-go-from-a-button-2026-10-23-1625)
- [Conditional compilation (2026-10-23, #1112)](conditional-compilation.md#conditional-compilation-2026-10-23-1112)
- [A built-in redefined, and a module's `#Const` against a project argument (2026-11-18, #4821, SP6)](conditional-compilation.md#a-built-in-redefined-and-a-modules-const-against-a-project-argument-2026-11-18-4821-sp6)
- [Off Windows: what `#If` reads in Excel for Mac (2026-11-18, #4821)](conditional-compilation.md#off-windows-what-if-reads-in-excel-for-mac-2026-11-18-4821), measured in Excel for Mac, not vb6.exe
- [A `#Const` with a Null operand, and a day-first date (2026-11-29, #5876, #5877, SP6)](conditional-compilation.md#a-const-with-a-null-operand-and-a-day-first-date-2026-11-29-5876-5877-sp6)
- [A Declare whose library or entry point is missing (2026-11-18, #4820, SP6)](a-declare-whose-library-or-entry-point-is-missing.md#a-declare-whose-library-or-entry-point-is-missing-2026-11-18-4820-sp6)
- [LongLong and LongPtr in 64-bit VBA7 (2026-11-14, #1548)](longlong-and-longptr-in-64-bit-vba7.md#longlong-and-longptr-in-64-bit-vba7-2026-11-14-1548), measured in Excel's VBA7, not vb6.exe
- [LongLong and LongPtr in 32-bit VBA7 (2026-11-17, #1548)](longlong-and-longptr-in-32-bit-vba7.md#longlong-and-longptr-in-32-bit-vba7-2026-11-17-1548)
- [VBA7's 64-bit syntax in vb6.exe, in active code (2026-11-16, #1548, SP6)](vba7s-64-bit-syntax-in-vb6exe.md#vba7s-64-bit-syntax-in-vb6exe-in-active-code-2026-11-16-1548-sp6)
- [MSForms' type library on 32-bit Windows, 64-bit Windows and the Mac (2026-11-22, #5150)](msforms-type-library-on-windows-and-mac.md#msforms-type-library-on-32-bit-windows-64-bit-windows-and-the-mac-2026-11-22-5150)
- [A form's Width and Height: the frame round its client area (2026-10-23, #1072)](a-forms-width-and-height-the-frame-round-its-client-area.md#a-forms-width-and-height-the-frame-round-its-client-area-2026-10-23-1072)
- [A form's window styles: BorderStyle, ControlBox, MinButton and MaxButton (2026-10-23, #1575)](a-forms-window-styles-borderstyle-controlbox-minbutton-and-maxbutton.md#a-forms-window-styles-borderstyle-controlbox-minbutton-and-maxbutton-2026-10-23-1575)
- [What VB6's designer changes when a form's BorderStyle changes (2026-11-21, #1596, design-time, IDE, SP6)](a-forms-window-styles-borderstyle-controlbox-minbutton-and-maxbutton.md#what-vb6s-designer-changes-when-a-forms-borderstyle-changes-2026-11-21-1596-design-time-ide-sp6)
- [Where the client origin goes when a form's BorderStyle changes (2026-11-22, #1596, design-time, IDE, SP6)](a-forms-window-styles-borderstyle-controlbox-minbutton-and-maxbutton.md#where-the-client-origin-goes-when-a-forms-borderstyle-changes-2026-11-22-1596-design-time-ide-sp6)
- [A form's window icon: no Icon line, (None), and an icon of its own (2026-10-24, #1594, SP6)](a-forms-window-icon-no-icon-line.md#a-forms-window-icon-no-icon-line-none-and-an-icon-of-its-own-2026-10-24-1594-sp6)
- [An Icon set at run time, and which image LoadPicture takes from an icon file (2026-11-18, #4603, SP6)](a-forms-window-icon-no-icon-line.md#an-icon-set-at-run-time-2026-11-18-4603-sp6)
- [An icon file with no 32-by-32 image, and images without their mask (2026-11-18, #4748, SP6)](a-forms-window-icon-no-icon-line.md#an-icon-file-with-no-32-by-32-image-and-images-without-their-mask-2026-11-18-4748-sp6)
- [Which image `ListImages.Add` takes from a form's icon (2026-12-22, #7588, SP6)](a-forms-window-icon-no-icon-line.md#which-image-listimagesadd-takes-from-a-forms-icon-2026-12-22-7588-sp6)
- [A form's own MouseIcon set at run time, and LoadPicture of a cursor file (2026-12-07, #6401, `/make`, native and p-code, SP6)](a-forms-own-mouseicon-set-at-run-time.md#a-forms-own-mouseicon-set-at-run-time-2026-12-07-6401-make-native-and-p-code-sp6)
- [LoadPicture of a cursor file, and the rest of a form's MouseIcon (2026-12-08, #6478, #6489, `/make`, native and p-code, SP6)](loadpicture-of-a-cursor-file-and-the-rest-of-a-forms-mouseicon.md#loadpicture-of-a-cursor-file-and-the-rest-of-a-forms-mouseicon-2026-12-08-6478-6489-make-native-and-p-code-sp6)
- [How a colour cursor from LoadPicture draws and saves (2026-12-09, #6525, `/make`, native and p-code, SP6)](how-a-colour-cursor-from-loadpicture-draws-and-saves.md#how-a-colour-cursor-from-loadpicture-draws-and-saves-2026-12-09-6525-make-native-and-p-code-sp6)
- [LoadPicture of a metafile: its Type, its size, where it goes and what SavePicture writes (2026-12-09, #6526, `/make`, native and p-code, SP6)](loadpicture-of-a-metafile.md#loadpicture-of-a-metafile-its-type-its-size-where-it-goes-and-what-savepicture-writes-2026-12-09-6526-make-native-and-p-code-sp6)
- [A PictureBox's and an Image's Picture and DragIcon, and a form's Picture (2026-12-08, #6531, #6562, `/make`, native and p-code, SP6)](a-pictureboxs-and-an-images-picture-and-dragicon-and-a-forms-picture.md#a-pictureboxs-and-an-images-picture-and-dragicon-and-a-forms-picture-2026-12-08-6531-6562-make-native-and-p-code-sp6)
- [A GIF given to a Picture or a DragIcon (2026-12-14, #6531, `/make`, native and p-code, SP6)](a-pictureboxs-and-an-images-picture-and-dragicon-and-a-forms-picture.md#a-gif-given-to-a-picture-or-a-dragicon-2026-12-14-6531-make-native-and-p-code-sp6)
- [A picture in the Properties window and the save, and the designer's caption icon (2026-11-21, #2715, #2716, #2872, design-time, IDE, SP6)](a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md#a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon-2026-11-21-2715-2716-2872-design-time-ide-sp6)
- [A bitmap's record, and a copied picture saved twice (2026-11-21, #21, design-time, IDE, SP6)](a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md#a-bitmaps-record-and-a-copied-picture-saved-twice-2026-11-21-21-design-time-ide-sp6)
- [The designer's frame for BorderStyle None and the two tool windows (2026-12-01, #5304, design-time, IDE, SP6)](a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md#the-designers-frame-for-borderstyle-none-and-the-two-tool-windows-2026-12-01-5304-design-time-ide-sp6)
- [A Fixed Dialog's designer frame and title bar, and a tool window's caption font (2026-12-01, #6042, design-time, IDE, SP6)](a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md#a-fixed-dialogs-designer-frame-and-title-bar-and-a-tool-windows-caption-font-2026-12-01-6042-design-time-ide-sp6)
- [The designer's title bar colours on Windows 10 (2026-12-22, #6155, design-time, IDE, SP6)](a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md#the-designers-title-bar-colours-on-windows-10-2026-12-22-6155-design-time-ide-sp6)
- [A form's Resize, Activate and Deactivate (2026-10-23, #994)](a-forms-resize-activate-and-deactivate.md#a-forms-resize-activate-and-deactivate-2026-10-23-994)
- [The active form hidden by `Visible`, and the last visible form hidden and shown (2026-11-14, #3936)](a-forms-resize-activate-and-deactivate.md#the-active-form-hidden-by-visible-and-the-last-visible-form-hidden-and-shown-2026-11-14-3936)
- [`Visible` while another form is modal, against `Show` and `Hide` (2026-11-16, #3936)](a-forms-resize-activate-and-deactivate.md#visible-while-another-form-is-modal-against-show-and-hide-2026-11-16-3936)
- [Minimised, maximised and restored, on five border styles (2026-12-22, #8008, `/make`, native and p-code, SP6)](a-forms-resize-activate-and-deactivate.md#minimised-maximised-and-restored-on-five-border-styles-2026-12-22-8008-make-native-and-p-code-sp6)
- [A form shown or hidden inside its own Load (2026-12-23, #8066, `/make`, native and p-code, SP6)](a-forms-resize-activate-and-deactivate.md#a-form-shown-or-hidden-inside-its-own-load-2026-12-23-8066-make-native-and-p-code-sp6)
- [Like (2026-10-23, #1547)](like.md#like-2026-10-23-1547)
- [InStr and InStrRev at the ends (2026-10-23, #1567)](instr-and-instrrev-at-the-ends.md#instr-and-instrrev-at-the-ends-2026-10-23-1567)
- [Option Compare Text, and VB6's text compare (2026-10-23, #1567)](option-compare-text-and-vb6s-text-compare.md#option-compare-text-and-vb6s-text-compare-2026-10-23-1567)
- [Text compare beyond Latin-1: width, kana and the double-byte locales (2026-11-21, #5105, SP6)](text-compare-beyond-latin-1-width-kana-and-the-double-byte-locales.md#text-compare-beyond-latin-1-width-kana-and-the-double-byte-locales-2026-11-21-5105-sp6)
- [Text compare: every full-width letter (2026-11-23, #5253, SP6)](text-compare-beyond-latin-1-width-kana-and-the-double-byte-locales.md#every-full-width-letter-2026-11-23-5253-sp6)
- [Text compare: each double-byte code page in full (2026-11-23, #5105, SP6)](text-compare-beyond-latin-1-width-kana-and-the-double-byte-locales.md#each-double-byte-code-page-in-full-2026-11-23-5105-sp6)
- [The Text order in 44 user locales (2026-11-21, #5105, SP6)](the-text-order-in-44-user-locales.md#the-text-order-in-44-user-locales-2026-11-21-5105-sp6)
- [One string set under every locale (2026-11-23, #5105, SP6)](the-text-order-in-44-user-locales.md#one-string-set-under-every-locale-2026-11-23-5105-sp6)
- [The Text order: each locale's own script, in 21 locales (2026-11-21, #5105, SP6)](the-text-order-in-44-user-locales.md#each-locales-own-script-2026-11-21-5105-sp6)
- [A compare of 2 or more: StrComp and InStr with a locale ID (2026-11-16, #4151)](option-compare-text-and-vb6s-text-compare.md#a-compare-of-2-or-more-strcomp-and-instr-with-a-locale-id-2026-11-16-4151)
- [The Text order under other user locales (2026-11-21, #1573, SP6)](option-compare-text-and-vb6s-text-compare.md#the-text-order-under-other-user-locales-2026-11-21-1573-sp6)
- [`Like` in `#If` and `#Const`, and a directive's text order (2026-10-23, #1598)](like-in-if-and-const-and-a-directives-text-order.md#like-in-if-and-const-and-a-directives-text-order-2026-10-23-1598)
- [A Let into an array variable (2026-10-23, #998, #1588)](a-let-into-an-array-variable.md#a-let-into-an-array-variable-2026-10-23-998-1588)
- [StrComp, StrConv, Environ, Switch and Error(), and the case of a character (2026-10-23, #1560)](strcomp-strconv-environ-switch-and-error.md#strcomp-strconv-environ-switch-and-error-and-the-case-of-a-character-2026-10-23-1560)
- [The case of a character under Turkish and three other user locales (2026-11-21, #797, SP6)](strcomp-strconv-environ-switch-and-error.md#the-case-of-a-character-under-turkish-and-three-other-user-locales-2026-11-21-797-sp6)
- [Err.Source after a run-time error and after Err.Raise (#1483)](when-err-is-cleared-and-what-a-running-handler-traps.md#errsource-after-a-run-time-error-and-after-errraise-1483)
- [When Err is cleared, and what a running handler traps (2026-10-23, #877)](when-err-is-cleared-and-what-a-running-handler-traps.md#when-err-is-cleared-and-what-a-running-handler-traps-2026-10-23-877)
- [Err.Source after a run-time error and after Err.Raise (2026-10-27, #1483)](err-source-after-a-run-time-error-and-err-raise.md#errsource-after-a-run-time-error-and-after-errraise-2026-10-27-1483)
- [`Time`, and eight Dies rows that already ran (2026-10-23, #1633)](time-and-eight-dies-rows-that-already-ran.md#time-and-eight-dies-rows-that-already-ran-2026-10-23-1633)
- [A Const declared with a type character (2026-10-23, #1614)](a-const-declared-with-a-type-character.md#a-const-declared-with-a-type-character-2026-10-23-1614)
- [A For counter written with a type character (2026-10-27, #739)](a-for-counter-written-with-a-type-character.md#a-for-counter-written-with-a-type-character-2026-10-27-739)
- [A String or Boolean counter, however it's declared (2026-12-22, #7583, `/make`, native and p-code, SP6)](a-for-counter-written-with-a-type-character.md#a-string-or-boolean-counter-however-its-declared-2026-12-22-7583-make-native-and-p-code-sp6)
- [A Next that names an undeclared variable (2026-12-22, #7583, `/make`, native and p-code, and IDE, SP6)](a-for-counter-written-with-a-type-character.md#a-next-that-names-an-undeclared-variable-2026-12-22-7583-make-native-and-p-code-and-ide-sp6)
- [A Function declared with a type character (2026-10-27, #740)](a-function-declared-with-a-type-character.md#a-function-declared-with-a-type-character-2026-10-27-740)
- [A name read with a type character (2026-10-27, #742)](a-name-read-with-a-type-character.md#a-name-read-with-a-type-character-2026-10-27-742)
- [An array written with its type character or its empty parentheses (2026-12-25, #8817, #8819)](an-array-written-with-its-type-character-or-its-empty-parentheses.md#an-array-written-with-its-type-character-or-its-empty-parentheses-2026-12-25-8817-8819)
- [A member used on something that is not an object (2026-10-27, #257)](a-member-used-on-something-that-is-not-an-object.md#a-member-used-on-something-that-is-not-an-object-2026-10-27-257)
- [An array or an Error value where a value is wanted (2026-12-25, `/make`, native and p-code, SP6)](an-array-or-an-error-value-where-a-value-is-wanted.md#an-array-or-an-error-value-where-a-value-is-wanted-2026-12-25-make-native-and-p-code-sp6)
- [`Is`, and an object parameter, given what isn't an object (2026-12-25, `/make`, native and p-code, SP6)](an-array-or-an-error-value-where-a-value-is-wanted.md#is-and-an-object-parameter-given-what-isnt-an-object-2026-12-25-make-native-and-p-code-sp6)
- [A compare argument, and when it is checked (2026-10-27, #881)](a-compare-argument-and-when-it-is-checked.md#a-compare-argument-and-when-it-is-checked-2026-10-27-881)
- [A standard module's Property procedures (2026-10-27, #977)](a-standard-modules-property-procedures.md#a-standard-modules-property-procedures-2026-10-27-977)
- [A control's Font object (2026-10-27, #934)](a-controls-font-object.md#a-controls-font-object-2026-10-27-934)
- [A form's own Font, unqualified, in its code (2026-12-12, #6816, `/make`, native and p-code, SP6)](a-controls-font-object.md#a-forms-own-font-unqualified-in-its-code-2026-12-12-6816-make-native-and-p-code-sp6)
- [The design-time Font dialog: its Script list, its sizes, and the Charset it writes (2026-11-21, #4338, design-time, IDE, SP6)](the-design-time-font-dialog-its-script-list-its-sizes-and-the-charset-it-writes.md#the-design-time-font-dialog-its-script-list-its-sizes-and-the-charset-it-writes-2026-11-21-4338-design-time-ide-sp6)
- [A free-standing StdFont: Bold, Weight 400 and 700, and one assignment after another (2026-11-19, #4807)](a-free-standing-stdfonts-bold-and-weight.md)
- [A free-standing StdFont: values of every type, and the font a Size, Charset or Name reads (2026-11-19, #4926, SP6)](a-free-standing-stdfonts-values-of-every-type.md)
- [AutoSize on a Label and a PictureBox (2026-10-27, #922)](autosize-on-a-label-and-a-picturebox.md#autosize-on-a-label-and-a-picturebox-2026-10-27-922)
- [What an AutoSize Label measures its caption by, and which edge stays (2026-11-19, #922, SP6)](autosize-on-a-label-and-a-picturebox.md#what-an-autosize-label-measures-its-caption-by-and-which-edge-stays-2026-11-19-922-sp6)
- [Which changes resize an AutoSize Label, captions of only line breaks, and AutoSize in the designer (2026-12-02, #922, SP6)](autosize-on-a-label-and-a-picturebox.md#which-changes-resize-an-autosize-label-captions-of-only-line-breaks-and-autosize-in-the-designer-2026-12-02-922-sp6)
- [Undo after VB6's designer resizes an AutoSize Label (2026-12-02, #922, IDE, SP6)](autosize-on-a-label-and-a-picturebox.md#undo-after-vb6s-designer-resizes-an-autosize-label-2026-12-02-922-ide-sp6)
- [An AutoSize PictureBox at load, with a flat border, a GIF or a JPEG, and with AutoSize set True (2026-12-09, #922, SP6)](autosize-on-a-label-and-a-picturebox.md#an-autosize-picturebox-at-load-with-a-flat-border-a-gif-or-a-jpeg-and-with-autosize-set-true-2026-12-09-922-sp6)
- [A size assigned while AutoSize is True, and what the next change does (2026-12-22, #922, `/make`, native and p-code, SP6)](autosize-on-a-label-and-a-picturebox.md#a-size-assigned-while-autosize-is-true-and-what-the-next-change-does-2026-12-22-922-make-native-and-p-code-sp6)
- [An aligned AutoSize PictureBox beside other aligned controls (2026-12-25, #7897, `/make`, native and p-code, SP6)](autosize-on-a-label-and-a-picturebox.md#an-aligned-autosize-picturebox-beside-other-aligned-controls-2026-12-25-7897-make-native-and-p-code-sp6)
- [An empty ListBox, an empty Image and a Label narrower than its caption, in VB6's designer and a run (2026-11-21, #927, #860, #921, SP6)](an-empty-listbox-an-empty-image-and-a-label-narrower-than-its-caption.md#an-empty-listbox-an-empty-image-and-a-label-narrower-than-its-caption-in-vb6s-designer-and-a-run-2026-11-21-927-860-921-sp6)
- [Where a Label of fixed size breaks its lines (2026-12-22, #5017, `/make`, native and p-code, and IDE, SP6)](an-empty-listbox-an-empty-image-and-a-label-narrower-than-its-caption.md#where-a-label-of-fixed-size-breaks-its-lines-2026-12-22-5017-make-native-and-p-code-and-ide-sp6)
- [Where a Label's lines and letters are, and how it breaks Japanese (2026-12-26, #5017, `/make`, SP6)](an-empty-listbox-an-empty-image-and-a-label-narrower-than-its-caption.md#where-a-labels-lines-and-letters-are-and-how-it-breaks-japanese-2026-12-26-5017-make-sp6)
- [An icon picture's size, and the image it draws (2026-11-14, #2626)](an-icon-pictures-size-and-the-image-it-draws.md#an-icon-pictures-size-and-the-image-it-draws-2026-11-14-2626)
- [An empty Picture, and what SavePicture writes (2026-11-21, #992, SP6)](loadpicture-file-kinds-and-file-errors.md#an-empty-picture-and-what-savepicture-writes-2026-11-21-992-sp6)
- [SavePicture's bytes, and the colour table it writes (2026-11-23, #992, SP6)](loadpicture-file-kinds-and-file-errors.md#savepictures-bytes-and-the-colour-table-it-writes-2026-11-23-992-sp6)
- [An Image's size when its Picture is set at run time (2026-11-20, #5010, SP6)](an-images-size-when-its-picture-is-set.md#an-images-size-when-its-picture-is-set-at-run-time-2026-11-20-5010-sp6)
- [The largest picture LoadPicture loads (2026-11-23, #5461, SP6)](the-largest-picture-loadpicture-loads.md#the-largest-picture-loadpicture-loads-2026-11-23-5461-sp6)
- [The Screen object (2026-10-28, #2431)](the-screen-object.md#the-screen-object-2026-10-28-2431)
- [Which fonts `Screen.Fonts` lists, and in what order (2026-12-12, #6818, `/make`, native and p-code, SP6)](the-screen-object.md#which-fonts-screenfonts-lists-and-in-what-order-2026-12-12-6818-make-native-and-p-code-sp6)
- [`Screen.MouseIcon`, and a control made while `Screen.MousePointer` is set (2026-12-25, #7589, `/make`, native and p-code, SP6)](the-screen-object.md#screenmouseicon-and-a-control-made-while-screenmousepointer-is-set-2026-12-25-7589-make-native-and-p-code-sp6)
- [The Printer object, with Microsoft Print to PDF (2026-12-16, #7109, `/make`, native and p-code, SP6)](the-printer-object-with-microsoft-print-to-pdf.md#the-printer-object-with-microsoft-print-to-pdf-2026-12-16-7109-make-native-and-p-code-sp6)
- [The Printer object, second sitting: font sizes, Print's edges and the settings (2026-12-17, #7107, `/make`, native and p-code, SP6)](the-printer-object-with-microsoft-print-to-pdf.md#the-printer-object-second-sitting-font-sizes-prints-edges-and-the-settings-2026-12-17-7107-make-native-and-p-code-sp6)
- [The Printer object, third sitting: `Page` after `EndDoc` member by member, Print's last edges and a FontSize sweep (2026-12-17, #7107, `/make`, native and p-code, SP6)](the-printer-object-with-microsoft-print-to-pdf.md#the-printer-object-third-sitting-page-after-enddoc-member-by-member-prints-last-edges-and-a-fontsize-sweep-2026-12-17-7107-make-native-and-p-code-sp6)
- [The Printer object, fourth sitting: the settings' values, the settings mid-page and across documents, and `Set Printer` to the printer already selected (2026-12-17, #7107, `/make`, native and p-code, SP6)](the-printer-object-with-microsoft-print-to-pdf.md#the-printer-object-fourth-sitting-the-settings-values-the-settings-mid-page-and-across-documents-and-set-printer-to-the-printer-already-selected-2026-12-17-7107-make-native-and-p-code-sp6)
- [The Printer's columns and zones from inside a column (2026-12-25, #989, `/make`, native and p-code, SP6, Windows 10)](the-printer-object-with-microsoft-print-to-pdf.md#the-printers-columns-and-zones-from-inside-a-column-2026-12-25-989-make-native-and-p-code-sp6-windows-10)
- [The control a shown form focuses (2026-10-28, #2436)](the-control-a-shown-form-focuses.md#the-control-a-shown-form-focuses-2026-10-28-2436)
- [A form's own ActiveControl (2026-10-28, #2437)](a-forms-own-activecontrol.md#a-forms-own-activecontrol-2026-10-28-2437)
- [A ParamArray parameter (2026-10-28, #2462)](a-paramarray-parameter.md#a-paramarray-parameter-2026-10-28-2462)
- [Array's lower bound under Option Base (2026-12-23, #7999, `/make`, native and p-code, SP6, and the IDE)](arrays-lower-bound-under-option-base.md#arrays-lower-bound-under-option-base-2026-12-23-7999-make-native-and-p-code-sp6-and-the-ide)
- [The MaskedEdBox: its mask, its Text and its keystrokes (2026-10-28, #1098)](the-maskededbox-mask-text-and-keystrokes.md#the-maskededbox-its-mask-its-text-and-its-keystrokes-2026-10-28-1098)
- [A D exponent in a source literal (2026-10-23, #1611)](a-d-exponent-in-a-source-literal.md#a-d-exponent-in-a-source-literal-2026-10-23-1611)
- [A signed exponent, and a lowercase e (2026-11-21, #482, SP6)](a-d-exponent-in-a-source-literal.md#a-signed-exponent-and-a-lowercase-e-2026-11-21-482-sp6)
- [A Currency suffix after a signed exponent (2026-11-21, #482, SP6)](a-d-exponent-in-a-source-literal.md#a-currency-suffix-after-a-signed-exponent-2026-11-21-482-sp6)
- [A Currency literal past the largest Currency (2026-12-23, #7914, `/make`, native and p-code, SP6)](a-d-exponent-in-a-source-literal.md#a-currency-literal-past-the-largest-currency-2026-12-23-7914-make-native-and-p-code-sp6)
- [GetSetting, SaveSetting, DeleteSetting and GetAllSettings (2026-10-23, #1562)](getsetting-savesetting-deletesetting-and-getallsettings.md#getsetting-savesetting-deletesetting-and-getallsettings-2026-10-23-1562)
- [A name declared twice (2026-10-23, #1622, #1499)](a-name-declared-twice.md#a-name-declared-twice-2026-10-23-1622-1499)
- [Next closing several loops (2026-10-27, #2393)](next-closing-several-loops.md#next-closing-several-loops-2026-10-27-2393)
- [For counters with longer names, and which Next ends which For (2026-12-26, #8943, `/make`, native and p-code, SP6)](for-counters-with-longer-names.md#for-counters-with-longer-names-and-which-next-ends-which-for-2026-12-26-8943-make-native-and-p-code-sp6)
- [What For Each takes, by the declared type (2026-12-26, #9063, `/make`, native and p-code, SP6)](what-for-each-takes-by-declared-type.md#what-for-each-takes-by-the-declared-type-2026-12-26-9063-make-native-and-p-code-sp6)
- [For Each with a longer name for its variable (2026-12-26, #9024, `/make`, native and p-code, SP6)](for-each-with-longer-names.md#for-each-with-a-longer-name-for-its-variable-2026-12-26-9024-make-native-and-p-code-sp6)
- [An array of controls or forms: what its elements take, and a copy in a Variant (2026-12-30, #9129, `/make`, native and p-code, SP6)](an-array-of-controls-or-forms-and-a-copy-in-a-variant.md#an-array-of-controls-or-forms-what-its-elements-take-and-a-copy-in-a-variant-2026-12-30-9129-make-native-and-p-code-sp6)
- [LOF, Loc, Seek and the Input function (2026-10-23, #1645)](lof-loc-seek-and-the-input-function.md#lof-loc-seek-and-the-input-function-2026-10-23-1645)
- [An Input file's buffer at its edge: EOF, Line Input and a file that grows (2026-11-19, #4944, SP6)](an-input-files-buffer-at-its-edge.md#an-input-files-buffer-at-its-edge-eof-line-input-and-a-file-that-grows-2026-11-19-4944-sp6)
- [VB6 on Windows set to code page 65001, UTF-8 (2026-11-21, #845, SP6)](vb6-on-windows-set-to-code-page-65001.md)
- [A declaration written with a type character (2026-10-27, #2409)](a-declaration-written-with-a-type-character.md#a-declaration-written-with-a-type-character-2026-10-27-2409)
- [A numeric literal ending in its point (2026-10-23, #1615)](a-numeric-literal-ending-in-its-point.md#a-numeric-literal-ending-in-its-point-2026-10-23-1615)
- [Random and Binary files, Get, Put and Len (2026-10-24, #1646)](random-and-binary-files-get-put-and-len.md#random-and-binary-files-get-put-and-len-2026-10-24-1646)
- [A Get whose array descriptor claims more elements than the file holds (2026-12-14, #7047, `/make`, native and p-code, SP6)](random-and-binary-files-get-put-and-len.md#a-get-whose-array-descriptor-claims-more-elements-than-the-file-holds-2026-12-14-7047-make-native-and-p-code-sp6)
- [What `Put` writes for comparisons, arithmetic and calls, and odd values read back by `Get` (2026-12-25, #7579, `/make`, native and p-code, SP6)](random-and-binary-files-get-put-and-len.md#what-put-writes-for-comparisons-arithmetic-and-calls-and-odd-values-read-back-by-get-2026-12-25-7579-make-native-and-p-code-sp6)
- [Unknown library statement calls (#867)](unknown-library-statement-calls.md#unknown-library-statement-calls-867)
- [Len of declared scalars and numeric expressions (#780)](len-of-declared-scalars-and-numeric-expressions.md#len-of-declared-scalars-and-numeric-expressions-780)
- [Len of a member named in full, on a form, a control, App, Err and Screen (2026-12-23, `/make`, native and p-code, SP6)](len-of-declared-scalars-and-numeric-expressions.md#len-of-a-member-of-a-with-target-2026-12-22-7583-make-native-and-p-code-sp6)
- [Len of a member of a With target (2026-12-22, #7583, `/make`, native and p-code, SP6)](len-of-declared-scalars-and-numeric-expressions.md#len-of-a-member-of-a-with-target-2026-12-22-7583-make-native-and-p-code-sp6)
- [A For loop with a fraction (2026-10-24, #983)](a-for-loop-with-a-fraction.md#a-for-loop-with-a-fraction-2026-10-24-983)
- [A Variant For counter that is its own limit or step (2026-12-24, #8420)](a-variant-for-counter-that-is-its-own-limit.md)
- [In-box controls: the ProgressBar (2026-10-25, #1082)](in-box-controls-the-progressbar.md#in-box-controls-the-progressbar-2026-10-25-1082)
- [How VB6's save writes a fractional or large Max (2026-11-28, #5838, IDE, SP6)](in-box-controls-the-progressbar.md#how-vb6s-save-writes-a-fractional-or-large-max-2026-11-28-5838-ide-sp6)
- [Min is written by the same rule (2026-11-29, #5838, IDE, SP6)](in-box-controls-the-progressbar.md#min-is-written-by-the-same-rule-2026-11-29-5838-ide-sp6)
- [How VB6's save writes a large Single: exponent form above 99999, with the digits a six-digit format prints (2026-12-08, #6570, IDE, SP6)](how-vb6s-save-writes-a-large-single.md#how-vb6s-save-writes-a-large-single-exponent-form-above-99999-with-the-digits-a-six-digit-format-prints-2026-12-08-6570-ide-sp6)
- [TabIndex and TabStop at run time (2026-10-26, #1974)](tabindex-and-tabstop-at-run-time.md#tabindex-and-tabstop-at-run-time-2026-10-26-1974)
- [A Toolbar and a TreeView in the order, and an element loaded at run time (2026-12-22, `/make`, native and p-code, SP6)](tabindex-and-tabstop-at-run-time.md#a-toolbar-and-a-treeview-in-the-order-and-an-element-loaded-at-run-time-2026-12-22-make-native-and-p-code-sp6)
- [Every kind of element loaded at run time, and a control made with Controls.Add (2026-12-23, #7880, `/make`, native and p-code, SP6)](tabindex-and-tabstop-at-run-time.md#every-kind-of-element-loaded-at-run-time-and-a-control-made-with-controlsadd-2026-12-23-7880-make-native-and-p-code-sp6)
- [Where the Tab key stops, with TabStop True and with it False (2026-12-23, #8058, `/make`, native and p-code, SP6)](tabindex-and-tabstop-at-run-time.md#where-the-tab-key-stops-with-tabstop-true-and-with-it-false-2026-12-23-8058-make-native-and-p-code-sp6)
- [TabStop saved as False, Shift+Tab, a click, and TabStop turned on again (2026-12-23, #8058, `/make`, native and p-code, SP6)](tabindex-and-tabstop-at-run-time.md#tabstop-saved-as-false-shifttab-a-click-and-tabstop-turned-on-again-2026-12-23-8058-make-native-and-p-code-sp6)
- [A control of any kind saved with no `TabIndex` line (2026-12-25, #7880, `/make`, native and p-code, SP6)](tabindex-and-tabstop-at-run-time.md#a-control-of-any-kind-saved-with-no-tabindex-line-2026-12-25-7880-make-native-and-p-code-sp6)
- [The Components dialog and an in-box library's lines (2026-10-26, #1103, design-time)](the-components-dialog-and-an-in-box-librarys-lines.md#the-components-dialog-and-an-in-box-librarys-lines-2026-10-26-1103-design-time)
- [A form's library lines follow its controls, and a paste into a project without the library (2026-12-02, #6125, #1458, design-time, IDE, SP6)](the-components-dialog-and-an-in-box-librarys-lines.md#a-forms-library-lines-follow-its-controls-and-a-paste-into-a-project-without-the-library-2026-12-02-6125-1458-design-time-ide-sp6)
- [Data-bound TextBox startup value (#859, #856)](data-bound-textbox-startup-value.md#data-bound-textbox-startup-value-859-856)
- [The byte-string functions (2026-10-25, #1510)](the-byte-string-functions.md#the-byte-string-functions-2026-10-25-1510)
- [Text to bytes and back: StrConv with vbFromUnicode and vbUnicode, and a Byte array as a String (2026-12-25, #8828, `/make`, native and p-code, SP6, Windows 10)](text-to-bytes-and-back.md)
- [InputB, by file mode (2026-11-19, #4895, SP6)](the-byte-string-functions.md#inputb-by-file-mode-2026-11-19-4895-sp6)
- [InputB on an Append file, and a file changed while it is open (2026-11-19, #4927, SP6)](a-file-changed-while-it-is-open.md#inputb-on-an-append-file-and-a-file-changed-while-it-is-open-2026-11-19-4927-sp6)
- [A form's Move (2026-10-26, #1569)](a-forms-move.md#a-forms-move-2026-10-26-1569)
- [A form's smallest size, by border style and title-bar buttons (2026-12-23, #7967, `/make`, native and p-code, SP6)](a-forms-move.md#a-forms-smallest-size-by-border-style-and-title-bar-buttons-2026-12-23-7967-make-native-and-p-code-sp6)
- [A date's fraction of a second (2026-10-26, #783)](a-dates-fraction-of-a-second.md#a-dates-fraction-of-a-second-2026-10-26-783)
- [A Date outside the Date range, and Date arithmetic across its edges (2026-11-30, #5951, SP6)](a-date-outside-the-date-range.md#a-date-outside-the-date-range-and-date-arithmetic-across-its-edges-2026-11-30-5951-sp6)
- [What the Locals and Watches windows show for a Date outside the range (2026-12-22, #7555, IDE, SP6)](a-date-outside-the-date-range.md#what-the-locals-and-watches-windows-show-for-one-2026-12-22-7555-ide-sp6)
- [True in a Byte, and a number past the Date range (2026-12-23, `/make`, SP6)](true-in-a-byte-and-a-number-past-the-date-range.md#true-in-a-byte-and-a-number-past-the-date-range-2026-12-23-make-sp6)
- [True in a Byte, and the words CBool reads (2026-12-24, #8383, `/make`, native and p-code, SP6)](true-in-a-byte-and-the-words-cbool-reads.md#true-in-a-byte-and-the-words-cbool-reads-2026-12-24-8383-make-native-and-p-code-sp6)
- [Where a floating-point intermediate is narrowed: comparisons, conversions and calls (2026-11-21, #1214, SP6)](where-a-floating-point-intermediate-is-narrowed.md#where-a-floating-point-intermediate-is-narrowed-comparisons-conversions-and-calls-2026-11-21-1214-sp6)
- [The rest of the narrowing points: `\`, Mod, a For limit, a subscript, a Single, Sgn, Log, Exp and Sin (2026-11-21, #1214, SP6)](where-a-floating-point-intermediate-is-narrowed.md#the-rest--mod-a-for-limit-a-subscript-a-single-sgn-log-exp-and-sin-2026-11-21-1214-sp6)
- [Floating-point intermediates keep the x87's precision until stored (2026-11-21, #1214, SP6)](floating-point-intermediates-keep-the-x87s-precision-until-stored.md#floating-point-intermediates-keep-the-x87s-precision-until-stored-2026-11-21-1214-sp6)
- [A single floating-point operation is rounded twice, to 64 bits and then to a double (2026-11-21, #1214, SP6)](floating-point-intermediates-keep-the-x87s-precision-until-stored.md#a-single-operation-is-rounded-twice-2026-11-21-1214-sp6)
- [Sin, Cos, Tan and Atn are the x87's, reduced by a 66-bit π (2026-11-21, #1214, SP6)](floating-point-intermediates-keep-the-x87s-precision-until-stored.md#sin-cos-tan-and-atn-are-the-x87s-reduced-by-a-66-bit-π-2026-11-21-1214-sp6)
- [What random small programs turned up (2026-12-25, `/make`, native and p-code, SP6)](what-random-small-programs-turned-up.md#what-random-small-programs-turned-up-2026-12-25-make-native-and-p-code-sp6)
- [`TimeSerial` with a negative result](what-random-small-programs-turned-up.md#timeserial-with-a-negative-result)
- [`DateSerial` around the year 100](what-random-small-programs-turned-up.md#dateserial-around-the-year-100)
- [Text added to a Date variable is read as `CDate` reads it](what-random-small-programs-turned-up.md#text-added-to-a-date-variable-is-read-as-cdate-reads-it)
- [`DateValue` and `TimeValue` of a number read its text](what-random-small-programs-turned-up.md#datevalue-and-timevalue-of-a-number-read-its-text)
- [A number that is no date, and one too large for a Long](what-random-small-programs-turned-up.md#a-number-that-is-no-date-and-one-too-large-for-a-long)
- [`Hex`, `Oct` and `String$` of a number](what-random-small-programs-turned-up.md#hex-oct-and-string-of-a-number)
- [Null beside text or a number that can't be used](what-random-small-programs-turned-up.md#null-beside-text-or-a-number-that-cant-be-used)
- [The text "True" in a bitwise operator, `\` and `Mod`](what-random-small-programs-turned-up.md#the-text-true-in-a-bitwise-operator--and-mod)
- [A Boolean `\` or `Mod` text](what-random-small-programs-turned-up.md#a-boolean--or-mod-text)
- [The type of `Round`, `Int`, `Fix`, `Len`, `LenB` and `DateDiff`](what-random-small-programs-turned-up.md#the-type-of-round-int-fix-len-lenb-and-datediff)
- [`Val`, `Str`, and an Empty beside a Byte](what-random-small-programs-turned-up.md#val-str-and-an-empty-beside-a-byte)
- [Dates and numbers that don't fit each other](what-random-small-programs-turned-up.md#dates-and-numbers-that-dont-fit-each-other)
- [A Double times 100, and `Int`](what-random-small-programs-turned-up.md#a-double-times-100-and-int)
- [`Select Case`, `For Each` and an index, one at a time](what-random-small-programs-turned-up.md#select-case-for-each-and-an-index-one-at-a-time)
- [Slips of VB6's own](what-random-small-programs-turned-up.md#slips-of-vb6s-own)
- [Floating point in 32-bit and 64-bit VBA7 (2026-11-22, #1214)](floating-point-in-32-bit-and-64-bit-vba7.md#floating-point-in-32-bit-and-64-bit-vba7-2026-11-22-1214), measured in Excel's VBA7, not vb6.exe
- [Rnd and Randomize (2026-10-26, #2117)](rnd-and-randomize.md#rnd-and-randomize-2026-10-26-2117)
- [Format's AMPM token (2026-10-26, #2040)](formats-ampm-token.md#formats-ampm-token-2026-10-26-2040)
- [Format of a number beyond Decimal's range (2026-10-26, #2118)](format-of-a-number-beyond-decimals-range.md#format-of-a-number-beyond-decimals-range-2026-10-26-2118)
- [Percent, currency, exponents and the three functions (2026-12-23, #8001, `/make`, native and p-code, SP6, and the IDE)](format-of-a-number-beyond-decimals-range.md#percent-currency-exponents-and-the-three-functions-2026-12-23-8001-make-native-and-p-code-sp6-and-the-ide)
- [Format's sections: the rounded zero, an empty section, and Null and Empty (2026-12-23, #8001, `/make`, native and p-code, SP6, and the IDE)](formats-sections-the-rounded-zero-null-and-empty.md#formats-sections-the-rounded-zero-an-empty-section-and-null-and-empty-2026-12-23-8001-make-native-and-p-code-sp6-and-the-ide)
- [Format's masks for text, its brackets, and its exponents (2026-12-23, #8001, `/make`, native and p-code, SP6, and the IDE)](formats-masks-for-text-brackets-and-exponents.md#formats-masks-for-text-its-brackets-and-its-exponents-2026-12-23-8001-make-native-and-p-code-sp6-and-the-ide)
- [A GlobalMultiUse class in a referenced library (2026-10-26, #1107)](a-globalmultiuse-class-in-a-referenced-library.md#a-globalmultiuse-class-in-a-referenced-library-2026-10-26-1107)
- [A class file's Instancing, read from its lines (2026-11-21, #21, IDE, SP6)](a-class-files-instancing-read-from-its-lines.md#a-class-files-instancing-read-from-its-lines-2026-11-21-21-ide-sp6)
- [Controls.Add and Controls.Remove (2026-10-26, #1556)](controls-add-and-controls-remove.md#controlsadd-and-controlsremove-2026-10-26-1556)
- [A control without a Font block takes the form's font (#2062)](form-font-inheritance.md)
- [What VB6's IDE saves for a control without a Font block (2026-11-28, #5836, IDE, SP6)](form-font-inheritance.md#what-vb6s-ide-saves-for-a-control-without-a-font-block-2026-11-28-5836-ide-sp6)
- [Other controls, and controls inside a container (2026-11-29, #5836, IDE, SP6)](form-font-inheritance.md#other-controls-and-controls-inside-a-container-2026-11-29-5836-ide-sp6)
- [Compile refusals: Continue Do, With Debug and a private field through Me](compile-refusals-continue-with-debug-and-me.md) — SP6 native and p-code measurements supplied in #2121.
- [A class's Private and Friend members, called from outside it (2026-12-12, #6826, `/make`, native and p-code, SP6)](a-classs-private-and-friend-members-called-from-outside.md#a-classs-private-and-friend-members-called-from-outside-it-2026-12-12-6826-make-native-and-p-code-sp6)
- [A member the class doesn't have, and its Private variable (2026-12-23, #7910, `/make`, native and p-code, SP6)](a-classs-private-and-friend-members-called-from-outside.md#a-member-the-class-doesnt-have-and-its-private-variable-2026-12-23-7910-make-native-and-p-code-sp6)
- [A compile error met while a program runs, with Compile On Demand on and off (2026-11-21, #833, IDE, SP6)](a-compile-error-met-while-a-program-runs.md#a-compile-error-met-while-a-program-runs-with-compile-on-demand-on-and-off-2026-11-21-833-ide-sp6)
- [A syntax error beside procedures that compile (2026-12-17, #7204, IDE, SP6)](a-compile-error-met-while-a-program-runs.md#a-syntax-error-beside-procedures-that-compile-2026-12-17-7204)
- [Start With Full Compile, Ctrl+F5 (2026-12-18, #7311, IDE, SP6)](a-compile-error-met-while-a-program-runs.md#start-with-full-compile-ctrlf5-2026-12-18-7311)
- [Where VB6 shows an error in a local declaration (2026-12-25, #8233, IDE and `/make`, SP6)](a-compile-error-met-while-a-program-runs.md#where-vb6-shows-an-error-in-a-local-declaration-2026-12-25-8233-ide-and-make-sp6)
- [What `/make` says for a syntax error or an unbalanced block (2026-11-20, #4415, SP6)](what-make-says-for-a-syntax-error-or-an-unbalanced-block.md#what-make-says-for-a-syntax-error-or-an-unbalanced-block-2026-11-20-4415-sp6)
- [Syntax errors at F5, and typed into the code window (2026-11-21, #830, SP6)](what-make-says-for-a-syntax-error-or-an-unbalanced-block.md#the-same-mistakes-at-f5-and-typed-into-the-code-window-2026-11-21-830-sp6)
- [A syntax error outside any procedure, at F5 and Ctrl+F5 (2026-12-22, #7370, IDE, SP6)](what-make-says-for-a-syntax-error-or-an-unbalanced-block.md#a-syntax-error-outside-any-procedure-at-f5-and-ctrlf5-2026-12-22-7370-ide-sp6)

- [A UserControl's containers, drawing and events](usercontrol-containers-drawing-and-events.md) (#1631, part C).
- [A control wider than the UserControl, Frame or PictureBox that holds it (2026-12-22, #7790, `/make`, native and p-code, SP6)](usercontrol-containers-drawing-and-events.md#a-control-wider-than-the-usercontrol-frame-or-picturebox-that-holds-it-2026-12-22-7790-make-native-and-p-code-sp6)
- [A UserControl instance's saved properties](usercontrol-files.md) (#1631, group 2A file-save subset).
- [A UDT copied whole, and arrays of a UDT (#178)](a-udt-copied-whole-and-arrays-of-a-udt.md)
- [A UDT copied whole, and arrays of a UDT (2026-10-26, #178)](a-udt-copied-whole-and-arrays-of-a-udt.md#a-udt-copied-whole-and-arrays-of-a-udt-2026-10-26-178)
- [Get and Put of Type arrays and array fields, As New and object array fields, and arguments on a field (2026-11-19, #4925)](a-udt-copied-whole-and-arrays-of-a-udt.md#get-and-put-of-type-arrays-and-array-fields-as-new-and-object-array-fields-and-arguments-on-a-field-2026-11-19-4925)
- [Locked arrays in Get, arrays held in a Variant field, stdole alias fields, and arguments on other fields (2026-12-14, #4925, #7008)](a-udt-copied-whole-and-arrays-of-a-udt.md#locked-arrays-in-get-arrays-held-in-a-variant-field-stdole-alias-fields-and-arguments-on-other-fields-2026-12-14-4925-7008)
- [A breakpoint on a procedure's End line or its header (2026-10-26, #2172, IDE)](a-breakpoint-on-a-procedures-end-line-or-its-header.md#a-breakpoint-on-a-procedures-end-line-or-its-header-2026-10-26-2172-ide)
- [The first and last lines of every kind of procedure (2026-12-24, IDE, SP6)](a-breakpoint-on-a-procedures-end-line-or-its-header.md#the-first-and-last-lines-of-every-kind-of-procedure-2026-12-24-ide-sp6)
- [The lines that close a block, or divide it (2026-12-24, IDE, SP6)](a-breakpoint-on-a-procedures-end-line-or-its-header.md#the-lines-that-close-a-block-or-divide-it-2026-12-24-ide-sp6)
- [Ctrl+Break in a loop with nothing in it (2026-12-24, IDE, SP6)](a-breakpoint-on-a-procedures-end-line-or-its-header.md#ctrlbreak-in-a-loop-with-nothing-in-it-2026-12-24-ide-sp6)
- [Clear All Breakpoints with a project group open (2026-11-21, #492, IDE, SP6)](clear-all-breakpoints-with-a-project-group-open.md#clear-all-breakpoints-with-a-project-group-open-2026-11-21-492-ide-sp6)
- [Break on an idle program, and a step off the end of an event handler (2026-11-16, #4261, IDE)](break-on-an-idle-program-and-a-step-off-an-event-handler.md#break-on-an-idle-program-and-a-step-off-the-end-of-an-event-handler-2026-11-16-4261-ide)
- [The Immediate window at a break, idle and at a statement (2026-12-24, IDE, SP6)](the-immediate-window-at-a-break.md)
- [What shows a value changed in the Immediate window (2026-12-24, IDE, SP6)](what-shows-a-value-changed-in-the-immediate-window.md)
- [Which window comes to the front: Continue, a step, and a modal form (2026-11-17, #4262, IDE)](break-on-an-idle-program-and-a-step-off-an-event-handler.md#which-window-comes-to-the-front-continue-a-step-and-a-modal-form-2026-11-17-4262-ide)
- [A breakpoint through edits above it, an Undo, and its own line's deletion (2026-11-21, #1053, IDE, SP6)](a-breakpoint-through-edits-above-it.md#a-breakpoint-through-edits-above-it-an-undo-and-its-own-lines-deletion-2026-11-21-1053-ide-sp6)
- [A bookmark through edits above it, an Undo, and its own line's deletion (2026-11-23, #5334, IDE, SP6)](a-bookmark-through-edits-above-it.md#a-bookmark-through-edits-above-it-an-undo-and-its-own-lines-deletion-2026-11-23-5334-ide-sp6)
- [Step Out across idle, and stepping through a startup Sub Main or form (2026-11-18, #4449, IDE)](break-on-an-idle-program-and-a-step-off-an-event-handler.md#step-out-across-idle-and-stepping-through-a-startup-sub-main-or-form-2026-11-18-4449-ide)
- [Stepping from a Ctrl+Break in a modal wait, nested modal waits, and an ordinary Step Out (2026-12-22, #7552, IDE, SP6)](break-on-an-idle-program-and-a-step-off-an-event-handler.md#stepping-from-a-ctrlbreak-in-a-modal-wait-nested-modal-waits-and-an-ordinary-step-out-2026-12-22-7552-ide-sp6)
- [Where Step Into stops around Dim, Static, Const and ReDim (2026-11-21, #4326, IDE, SP6)](where-step-into-stops-around-dim-static-const-and-redim.md#where-step-into-stops-around-dim-static-const-and-redim-2026-11-21-4326-ide-sp6)
- [Step Into for every kind of procedure, in a form and a class (2026-12-24, #5295, IDE, SP6)](where-step-into-stops-around-dim-static-const-and-redim.md#step-into-for-every-kind-of-procedure-in-a-form-and-a-class-2026-12-24-5295-ide-sp6)
- [A multiple selection in the designer, and Align (2026-10-26, #2181, design-time, IDE)](a-multiple-selection-in-the-designer-and-align.md#a-multiple-selection-in-the-designer-and-align-2026-10-26-2181-design-time-ide)
- [A UserControl's own properties at run time (2026-10-26, #1631)](a-usercontrols-own-properties-at-run-time.md#a-usercontrols-own-properties-at-run-time-2026-10-26-1631)
- [Ambient, at design time and at run time (2026-11-16, #4149, design-time, IDE, SP6)](a-usercontrols-own-properties-at-run-time.md#ambient-at-design-time-and-at-run-time-2026-11-16-4149-design-time-ide-sp6)
- [AmbientChanged when a form's colours or font change at run time (2026-11-18, #4448, SP6)](a-usercontrols-own-properties-at-run-time.md#ambientchanged-when-a-forms-colours-or-font-change-at-run-time-2026-11-18-4448-sp6)
- [Ambient on other containers, at design time, and `Ambient.Palette` (2026-12-22, #7581, SP6)](a-usercontrols-own-properties-at-run-time.md#ambient-on-other-containers-at-design-time-and-ambientpalette-2026-12-22-7581-sp6)
- [Ambient on an MDI form's Toolbar and in a ControlContainer UserControl, and what Palette is (2026-12-22, #7699, `/make`, native and p-code, SP6)](a-usercontrols-own-properties-at-run-time.md#ambient-on-an-mdi-forms-toolbar-and-in-a-controlcontainer-usercontrol-and-what-palette-is-2026-12-22-7699-make-native-and-p-code-sp6)
- [`Show` and `Hide` when the control is hidden before its first `Show` (2026-12-25, #6899, `/make`, native and p-code, SP6)](a-usercontrols-own-properties-at-run-time.md#show-and-hide-when-the-control-is-hidden-before-its-first-show-2026-12-25-6899-make-native-and-p-code-sp6)
- [A UserControl's own properties in the designer and the files (2026-10-26, #1631, design-time, IDE)](a-usercontrols-own-properties-in-the-designer-and-the-files.md#a-usercontrols-own-properties-in-the-designer-and-the-files-2026-10-26-1631-design-time-ide)
- [Where a container's menus go: after its windowless controls (2026-12-12, #6925)](a-usercontrols-own-properties-in-the-designer-and-the-files.md#where-the-menus-go-2026-12-12-6925)
- [Where a save puts a library control beside a project UserControl (2026-12-25, #6932, design-time, IDE, SP6)](a-usercontrols-own-properties-in-the-designer-and-the-files.md#where-a-save-puts-a-library-control-beside-a-project-usercontrol-2026-12-25-6932-design-time-ide-sp6)
- [What VB6 writes for each of a UserControl's settings, and StandardSize's two sizes (2026-12-22, #7574, design-time, IDE, SP6)](a-usercontrols-own-properties-in-the-designer-and-the-files.md#what-vb6-writes-for-each-of-a-usercontrols-settings-and-standardsizes-two-sizes-2026-12-22-7574-design-time-ide-sp6)
- [Its Font, scale, MouseIcon, Palette and PropertyPages lines (2026-12-25, #7574, IDE, SP6)](a-usercontrols-own-properties-in-the-designer-and-the-files.md#its-font-scale-mouseicon-palette-and-propertypages-lines-2026-12-25-7574-ide-sp6)
- [A project or a UserControl renamed, with the control on a form (2026-12-30, design-time, IDE, SP6)](a-project-or-a-usercontrol-renamed-with-the-control-on-a-form.md#a-project-or-a-usercontrol-renamed-with-the-control-on-a-form-2026-12-30-design-time-ide-sp6)
- [An InvisibleAtRuntime UserControl keeps its own properties on re-save (2026-12-08, #6564, IDE, SP6)](an-invisible-usercontrols-own-properties-on-re-save.md#an-invisibleatruntime-usercontrol-keeps-its-own-properties-on-re-save-2026-12-08-6564-ide-sp6)
- [In-box controls: the ImageList (2026-10-26, #1083)](in-box-controls-the-imagelist.md#in-box-controls-the-imagelist-2026-10-26-1083)
- [Conversions into the ImageList's properties, and keys that differ only in case (2026-12-22, #7588, SP6)](in-box-controls-the-imagelist.md#conversions-into-the-imagelists-properties-and-keys-that-differ-only-in-case-2026-12-22-7588-sp6)
- [Strings, objects, sizes and pictures given to the ImageList, and the members it hasn't got (2026-12-22, #7700, SP6)](in-box-controls-the-imagelist.md#strings-objects-sizes-and-pictures-given-to-the-imagelist-and-the-members-it-hasnt-got-2026-12-22-7700-sp6)
- [An ImageList with one of ImageWidth and ImageHeight set before its first picture (2026-12-26, SP6)](in-box-controls-the-imagelist.md#one-of-imagewidth-and-imageheight-set-before-the-first-picture-2026-12-26-sp6)
- [Which pictures an ImageList takes in code, and where they can go (2026-12-26, #8962, `/make`, native and p-code, SP6)](in-box-controls-the-imagelist.md#which-pictures-an-imagelist-takes-in-code-and-where-they-can-go-2026-12-26-8962-make-native-and-p-code-sp6)
- [In-box controls: the StatusBar (2026-10-26, #1087)](in-box-controls-the-statusbar.md#in-box-controls-the-statusbar-2026-10-26-1087)
- [StatusBar: where the bar goes when an ordinary form is resized (2026-12-22, `/make`, native and p-code, SP6)](in-box-controls-the-statusbar.md#where-the-bar-goes-when-an-ordinary-form-is-resized-2026-12-22-make-native-and-p-code-sp6)
- [StatusBar: Panels: argument counts, keys by case, conversions, Tag, Picture, a removed panel and lengths (2026-11-19, #4882)](in-box-controls-the-statusbar.md#panels-argument-counts-keys-by-case-conversions-tag-picture-a-removed-panel-and-lengths-2026-11-19-4882)
- [Its Font at run time (2026-12-22, #7585, `/make`, native and p-code, and `/runexit`, SP6)](in-box-controls-the-statusbar.md#its-font-at-run-time-2026-12-22-7585-make-native-and-p-code-and-runexit-sp6)
- [On a form that is minimized (2026-12-25, #7861, `/make`, native and p-code, SP6)](in-box-controls-the-statusbar.md#on-a-form-that-is-minimized-2026-12-25-7861-make-native-and-p-code-sp6)
- [In-box controls: the 5.0 common controls beside the 6.0 ones (2026-12-27, #9059, native and p-code, SP6)](in-box-controls-the-5.0-common-controls.md#in-box-controls-the-50-common-controls-beside-the-60-ones-2026-12-27-9059-native-and-p-code-sp6)
- [A StatusBar's Font on re-save: absent stays absent, and a block keeps its GUID (2026-12-08, #6554, IDE, SP6)](a-statusbars-font-on-re-save.md#a-statusbars-font-on-re-save-absent-stays-absent-and-a-block-keeps-its-guid-2026-12-08-6554-ide-sp6)
- [An add-on control whose form has no `_ExtentX` and `_ExtentY` lines (2026-12-29, #9238, #9241, IDE and `/make`, SP6)](an-add-on-control-whose-form-has-no-extent-lines.md#an-add-on-control-whose-form-has-no-_extentx-and-_extenty-lines-2026-12-29-9238-9241-ide-and-make-sp6)
- [In-box controls: the Toolbar (2026-10-26, #1088)](in-box-controls-the-toolbar.md#in-box-controls-the-toolbar-2026-10-26-1088)
- [A Buttons bag in another order (2026-11-21, #21, design-time, IDE, SP6)](in-box-controls-the-toolbar.md#a-buttons-bag-in-another-order-2026-11-21-21-design-time-ide-sp6)
- [Toolbar: A button's Image from other types, keys by case, and the Hot and Disabled lists (2026-11-16, #4147)](in-box-controls-the-toolbar.md#a-buttons-image-from-other-types-keys-by-case-and-the-hot-and-disabled-lists-2026-11-16-4147)
- [Toolbar: list bindings by value type, alternate-list geometry, a button's Image by type, and saved references (2026-11-21, #4407, SP6)](in-box-controls-the-toolbar.md#list-bindings-by-value-type-alternate-list-geometry-a-buttons-image-by-type-and-saved-references-2026-11-21-4407-sp6)
- [Toolbar: drawing a disabled or hot button with no alternate list (2026-11-22, #4407, console, SP6)](in-box-controls-the-toolbar.md#drawing-a-disabled-or-hot-button-with-no-alternate-list-2026-11-22-4407-console-sp6)
- [Toolbar: list bindings through a Variant, and alternate lists by size and emptiness (2026-12-14, #4407, SP6)](in-box-controls-the-toolbar.md#list-bindings-through-a-variant-and-alternate-lists-by-size-and-emptiness-2026-12-14-4407-sp6)
- [Saved lists of different sizes, a reference by index, and a disabled caption (2026-12-25, #4407, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#saved-lists-of-different-sizes-a-reference-by-index-and-a-disabled-caption-2026-12-25-4407-make-native-and-p-code-sp6)
- [Toolbar: a tab in a caption, in session 0's font (2026-12-14, #6936, SP6)](in-box-controls-the-toolbar.md#a-tab-in-a-caption-in-session-0s-font-2026-12-14-6936-sp6)
- [Toolbar: a button-less bar's height at load, its saved Height and its ButtonHeight (2026-12-15, #7191, SP6)](in-box-controls-the-toolbar.md#a-button-less-bars-height-at-load-its-saved-height-and-its-buttonheight-2026-12-15-7191-make-native-and-p-code-sp6)
- [Toolbar: what a bar paints beside its buttons, and its height by Style (2026-12-16, #7205, SP6)](in-box-controls-the-toolbar.md#what-a-bar-paints-beside-its-buttons-and-its-height-by-style-2026-12-16-7205-make-native-and-p-code-sp6)
- [Toolbar: an empty bar saved with Style 1, and Style changed both ways (2026-12-16, #7233, SP6)](in-box-controls-the-toolbar.md#an-empty-bar-saved-with-style-1-and-style-changed-both-ways-2026-12-16-7233-make-native-and-p-code-sp6)
- [Toolbar: an empty flat bar's height at load by ButtonHeight, and Style changed on bars whose two heights disagree (2026-12-17, #7210, #7233, SP6)](in-box-controls-the-toolbar.md#an-empty-flat-bars-height-at-load-by-buttonheight-and-style-changed-on-bars-whose-two-heights-disagree-2026-12-17-7210-7233-make-native-and-p-code-sp6)
- [Toolbar: controls held by a bar, and a bar control array, on an ordinary form (2026-12-17, #7309, #7310, SP6)](in-box-controls-the-toolbar.md#controls-held-by-a-bar-and-a-bar-control-array-on-an-ordinary-form-2026-12-17-7309-7310-make-native-and-p-code-sp6)
- [Toolbar: bars that hold nothing, on an ordinary form: the form's width, a button's Left, and wrapping (2026-12-17, #7344, #7345, SP6)](in-box-controls-the-toolbar.md#bars-that-hold-nothing-on-an-ordinary-form-the-forms-width-a-buttons-left-and-wrapping-2026-12-17-7344-7345-make-native-and-p-code-sp6)
- [Toolbar: where a wrapping bar breaks its rows, and its Height (2026-12-18, #7356, SP6)](in-box-controls-the-toolbar.md#where-a-wrapping-bar-breaks-its-rows-and-its-height-2026-12-18-7356-make-native-and-p-code-sp6)
- [Toolbar: a bar at Align 0, 3 or 4 on an ordinary form (2026-12-18, #7378, SP6)](in-box-controls-the-toolbar.md#a-bar-at-align-0-3-or-4-on-an-ordinary-form-2026-12-18-7378-make-native-and-p-code-sp6)
- [Toolbar: an empty flat bar's height at load for three more button heights, and on the bottom edge (2026-12-22, #7268, SP6)](in-box-controls-the-toolbar.md#an-empty-flat-bars-height-at-load-for-three-more-button-heights-and-on-the-bottom-edge-2026-12-22-7268-make-native-and-p-code-sp6)
- [An empty flat bar's height by `ButtonHeight`, from 16 to 39 pixels, and on an MDI form (2026-12-25, #7824, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#an-empty-flat-bars-height-by-buttonheight-from-16-to-39-pixels-and-on-an-mdi-form-2026-12-25-7824-make-native-and-p-code-sp6)
- [Toolbar: a wrapping bar whose separator or placeholder comes after a break (2026-12-22, #7399, SP6)](in-box-controls-the-toolbar.md#a-wrapping-bar-whose-separator-or-placeholder-comes-after-a-break-2026-12-22-7399-make-native-and-p-code-sp6)
- [The wrap rule at more widths, and each button's place (2026-12-25, #7863, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#the-wrap-rule-at-more-widths-and-each-buttons-place-2026-12-25-7863-make-native-and-p-code-sp6)
- [Separate bars sharing an edge of an ordinary form (2026-12-22, #7402, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#separate-bars-sharing-an-edge-of-an-ordinary-form-2026-12-22-7402-make-native-and-p-code-sp6)
- [`Load` of new elements into a Toolbar array on an ordinary form (2026-12-22, #7400, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#load-of-new-elements-into-a-toolbar-array-on-an-ordinary-form-2026-12-22-7400-make-native-and-p-code-sp6)
- [`Load` of a Toolbar element on an MDI form, at each `Align`, and from a template that has been changed (2026-12-25, #8371, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#load-of-a-toolbar-element-on-an-mdi-form-at-each-align-and-from-a-template-that-has-been-changed-2026-12-25-8371-make-native-and-p-code-sp6)
- [Left and right bars: buttons that wrap, captions, a flat bar, and a top bar beside them (2026-12-22, #7432, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#left-and-right-bars-buttons-that-wrap-captions-a-flat-bar-and-a-top-bar-beside-them-2026-12-22-7432-make-native-and-p-code-sp6)
- [Side bars again: two on one side, no buttons, buttons changed at run time, and `Align` 0 (2026-12-25, #7432, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#side-bars-again-two-on-one-side-no-buttons-buttons-changed-at-run-time-and-align-0-2026-12-25-7432-make-native-and-p-code-sp6)
- [Toolbar: what sits below, or above, a bar whose buttons have wrapped (2026-12-22, #7817, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#what-sits-below-or-above-a-bar-whose-buttons-have-wrapped-2026-12-22-7817-make-native-and-p-code-sp6)
- [Toolbar: a program that moves an aligned bar (2026-12-22, #7402, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#a-program-that-moves-an-aligned-bar-2026-12-22-7402-make-native-and-p-code-sp6)
- [Several Toolbars on one edge: their order, and where a hidden one is (2026-12-22, #7402, #7817, `/make`, native and p-code, SP6)](several-toolbars-on-one-edge-their-order-and-where-a-hidden-one-is.md#several-toolbars-on-one-edge-their-order-and-where-a-hidden-one-is-2026-12-22-7402-7817-make-native-and-p-code-sp6)
- [Bottom Toolbars level with each other: the one in front goes outside (2026-12-25, #7894, `/make`, native and p-code, SP6)](several-toolbars-on-one-edge-their-order-and-where-a-hidden-one-is.md#bottom-toolbars-level-with-each-other-the-one-in-front-goes-outside-2026-12-25-7894-make-native-and-p-code-sp6)
- [Its sizes on a form scaled in pixels or a user scale (2026-12-22, #7717, `/make`, native and p-code, and `/runexit`, SP6)](in-box-controls-the-toolbar.md#its-sizes-on-a-form-scaled-in-pixels-or-a-user-scale-2026-12-22-7717-make-native-and-p-code-and-runexit-sp6)
- [An empty bar on a form with a scale (2026-12-25, #7717, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#an-empty-bar-on-a-form-with-a-scale-2026-12-25-7717-make-native-and-p-code-sp6)
- [After a placeholder, and on a scale with an origin or a negative size (2026-12-22, #7717, `/make`, native and p-code, and IDE, SP6)](in-box-controls-the-toolbar.md#after-a-placeholder-and-on-a-scale-with-an-origin-or-a-negative-size-2026-12-22-7717-make-native-and-p-code-and-ide-sp6)
- [One rule for a wrapped bar's rows, at more widths (2026-12-22, #7863, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#one-rule-for-a-wrapped-bars-rows-at-more-widths-2026-12-22-7863-make-native-and-p-code-sp6)
- [A Toolbar inside a Frame or a PictureBox (2026-12-25, #7859, `/make`, native and p-code, SP6)](in-box-controls-the-toolbar.md#a-toolbar-inside-a-frame-or-a-picturebox-2026-12-25-7859-make-native-and-p-code-sp6)
- [Which values the common controls take (2026-12-25, #8913, `/make`, native and p-code, SP6)](which-values-the-common-controls-take.md#which-values-the-common-controls-take-2026-12-25-8913-make-native-and-p-code-sp6)
- [The Tag of a node, a button, a panel and the like (2026-12-25, #8913, `/make`, native and p-code, SP6)](which-values-the-common-controls-take.md#the-tag-of-a-node-a-button-a-panel-and-the-like-2026-12-25-8913-make-native-and-p-code-sp6)
- [Where a ListItem's colour comes from, and how wide a column may be (2026-12-25, #8913, `/make`, native and p-code, SP6)](which-values-the-common-controls-take.md#where-a-listitems-colour-comes-from-and-how-wide-a-column-may-be-2026-12-25-8913-make-native-and-p-code-sp6)
- [An array given to a number or a String (2026-12-25, #8913, `/make`, native and p-code, SP6)](which-values-the-common-controls-take.md#an-array-given-to-a-number-or-a-string-2026-12-25-8913-make-native-and-p-code-sp6)
- [In-box controls: the ListView (2026-10-26, #1085)](in-box-controls-the-listview.md#in-box-controls-the-listview-2026-10-26-1085)
- [The ListView's font: items, sub-items, headers and the label editor (2026-11-21, #2895, SP6)](in-box-controls-the-listview.md#the-font-items-sub-items-headers-and-the-label-editor-2026-11-21-2895-sp6)
- [When a sorted list sorts, in full (2026-12-23, #8101, `/make`, native and p-code, SP6)](in-box-controls-the-listview.md#when-a-sorted-list-sorts-in-full-2026-12-23-8101-make-native-and-p-code-sp6)
- [Column widths (2026-12-23, #8071, `/make`, native and p-code, SP6)](in-box-controls-the-listview.md#column-widths-2026-12-23-8071-make-native-and-p-code-sp6)
- [`For Each` while the list changes, and TreeView's Nodes (2026-12-23, #8071, `/make`, native and p-code, SP6)](in-box-controls-the-listview.md#for-each-while-the-list-changes-and-treeviews-nodes-2026-12-23-8071-make-native-and-p-code-sp6)
- [Two texts that differ only in their punctuation (2026-12-25, #8223, `/make`, native and p-code, SP6)](in-box-controls-the-listview.md#two-texts-that-differ-only-in-their-punctuation-2026-12-25-8223-make-native-and-p-code-sp6)
- [In-box controls: the TreeView (2026-10-27, #1086)](in-box-controls-the-treeview.md#in-box-controls-the-treeview-2026-10-27-1086)
- [A TreeView's selected node without the focus, and disabled (2026-12-26, SP6)](in-box-controls-the-treeview.md#the-selected-node-without-the-focus-and-in-a-disabled-treeview-2026-12-26-sp6)
- [The TreeView: pictures at the nodes: which one, where, and what `Image` takes (2026-12-30, #9285, `/make`, native and p-code, SP6)](in-box-controls-the-treeview.md#pictures-at-the-nodes-which-one-where-and-what-image-takes-2026-12-30-9285-make-native-and-p-code-sp6)
- [In-box controls: the CommonDialog (2026-10-27, #1084)](in-box-controls-the-commondialog.md#in-box-controls-the-commondialog-2026-10-27-1084)
- [In-box controls: the Winsock (2026-12-26, #6394, `/make`, native and p-code, SP6)](in-box-controls-the-winsock.md#in-box-controls-the-winsock-2026-12-26-6394-make-native-and-p-code-sp6)
- [A Winsock, an Internet Transfer control and an MSComm on a form (2026-12-26, #6394, #6395, #9039, IDE and `/make`, SP6)](in-box-controls-the-winsock.md#a-winsock-an-internet-transfer-control-and-an-mscomm-on-a-form-2026-12-26-6394-6395-9039-ide-and-make-sp6)
- [In-box controls: the SSTab (2026-10-27, #1090)](in-box-controls-the-sstab.md#in-box-controls-the-sstab-2026-10-27-1090)
- [The SSTab: TabPicture at run time (2026-11-16, #3426, SP6)](in-box-controls-the-sstab.md#tabpicture-at-run-time-2026-11-16-3426-sp6)
- [The SSTab: saved TabHeight and TabMaxWidth, and reading them in each ScaleMode (2026-11-19, #4953, SP6)](in-box-controls-the-sstab.md#saved-tabheight-and-tabmaxwidth-and-reading-them-in-each-scalemode-2026-11-19-4953-sp6)
- [SSTab: assigning in every ScaleMode, the edges, a flipped scale, and 1,100 reads (2026-11-21, #4970, SP6)](in-box-controls-the-sstab.md#assigning-in-every-scalemode-the-edges-a-flipped-scale-and-1100-reads-2026-11-21-4970-sp6)
- [What VB6's save writes for an SSTab drawn in the designer (2026-11-21, #2696, design-time, IDE, SP6)](in-box-controls-the-sstab.md#what-vb6s-save-writes-for-an-sstab-drawn-in-the-designer-2026-11-21-2696-design-time-ide-sp6)
- [A tab's picture saved in the form's `.frx` (2026-12-22, #7566, IDE and `/make`, native and p-code, SP6)](in-box-controls-the-sstab.md#a-tabs-picture-saved-in-the-forms-frx-2026-12-22-7566-ide-and-make-native-and-p-code-sp6)
- [Five OCX controls on an SSTab's pages (2026-12-22, #7529, `/make`, native and p-code, and IDE, SP6)](in-box-controls-the-sstab.md#five-ocx-controls-on-an-sstabs-pages-2026-12-22-7529-make-native-and-p-code-and-ide-sp6)
- [The keys with one SSTab inside another (2026-12-25, #8175, `/make`, native and p-code, SP6)](in-box-controls-the-sstab.md#the-keys-with-one-sstab-inside-another-2026-12-25-8175-make-native-and-p-code-sp6)
- [A control assigned to an SSTab's TabPicture (2026-11-16, #3426, SP6 native and p-code)](a-control-assigned-to-an-sstabs-tabpicture.md#a-control-assigned-to-an-sstabs-tabpicture-2026-11-16-3426-sp6-native-and-p-code)
- [An SSTab's tab lists that name control-array elements (2026-12-07, #6402, SP6 native and p-code, and the IDE's save)](an-sstabs-tab-lists-that-name-control-array-elements.md#an-sstabs-tab-lists-that-name-control-array-elements-2026-12-07-6402-sp6-native-and-p-code-and-the-ides-save)
- [VB6's save of a tab list: an unresolved name beside names that resolve, and the order it writes (2026-12-07, #6456, the IDE's save, SP6)](an-sstabs-tab-lists-that-name-control-array-elements.md#vb6s-save-of-a-tab-list-an-unresolved-name-beside-names-that-resolve-and-the-order-it-writes-2026-12-07-6456-the-ides-save-sp6)
- [A control's Enabled inside a disabled container (2026-10-27)](a-controls-enabled-inside-a-disabled-container.md#a-controls-enabled-inside-a-disabled-container-2026-10-27)
- [An OCX control's Enabled inside a disabled container (2026-12-22, #7537, SP6)](a-controls-enabled-inside-a-disabled-container.md#an-ocx-controls-enabled-inside-a-disabled-container-2026-12-22-7537-make-native-and-p-code-sp6)
- [An Animation, a Toolbar and a MonthView inside a disabled container (2026-12-22, #7691, `/make`, native and p-code, SP6)](a-controls-enabled-inside-a-disabled-container.md#an-animation-a-toolbar-and-a-monthview-inside-a-disabled-container-2026-12-22-7691-make-native-and-p-code-sp6)
- [Ten Common Controls inside a disabled Frame (2026-12-22, #7788, `/make`, native and p-code, SP6)](a-controls-enabled-inside-a-disabled-container.md#ten-common-controls-inside-a-disabled-frame-2026-12-22-7788-make-native-and-p-code-sp6)
- [How a control is drawn inside a disabled container (2026-12-22, #7788, `/make`, native and p-code, SP6)](a-controls-enabled-inside-a-disabled-container.md#how-a-control-is-drawn-inside-a-disabled-container-2026-12-22-7788-make-native-and-p-code-sp6)
- [Enabled on a disabled form, and a menu's Enabled and Checked (2026-12-22, #7970, `/make`, native and p-code, SP6)](a-controls-enabled-inside-a-disabled-container.md#enabled-on-a-disabled-form-and-a-menus-enabled-and-checked-2026-12-22-7970-make-native-and-p-code-sp6)
- [In-box controls: the MSFlexGrid (2026-10-27, #1099)](in-box-controls-the-msflexgrid.md#in-box-controls-the-msflexgrid-2026-10-27-1099)
- [FixedCols, and the first row shown when others go (2026-12-26, #9023, `/make`, native and p-code, SP6)](in-box-controls-the-msflexgrid.md#fixedcols-and-the-first-row-shown-when-others-go-2026-12-26-9023-make-native-and-p-code-sp6)
- [Values that aren't text, in a cell and as an index (2026-12-23, #8079, `/make`, native and p-code, SP6)](in-box-controls-the-msflexgrid.md#values-that-arent-text-in-a-cell-and-as-an-index-2026-12-23-8079-make-native-and-p-code-sp6)
- [In-box controls: the RichTextBox (2026-10-27, #1100)](in-box-controls-the-richtextbox.md#in-box-controls-the-richtextbox-2026-10-27-1100)
- [A pasted RichTextBox's Enabled line on save (2026-12-08, #6384, design-time, IDE, SP6)](a-pasted-richtextboxs-enabled-line.md#a-pasted-richtextboxs-enabled-line-on-save-2026-12-08-6384-design-time-ide-sp6)
- [A RichTextBox's Enabled line alternates from save to save (2026-12-09, #6582, IDE, SP6)](a-richtextboxs-enabled-line-alternates.md#a-richtextboxs-enabled-line-alternates-from-save-to-save-2026-12-09-6582-ide-sp6)
- [Where a RichTextBox writes its MouseIcon: after TextRTF, before Font (2026-12-08, #6571, IDE, SP6)](where-a-richtextbox-writes-its-mouseicon.md#where-a-richtextbox-writes-its-mouseicon-after-textrtf-before-font-2026-12-08-6571-ide-sp6)
- [In-box controls: the TabStrip (2026-10-27, #1089)](in-box-controls-the-tabstrip.md#in-box-controls-the-tabstrip-2026-10-27-1089)
- [The TabStrip: the inside, the tabs' places and their pictures, in every layout (2026-12-30, #1089, `/make`, native and p-code, SP6)](in-box-controls-the-tabstrip.md#the-inside-the-tabs-places-and-their-pictures-in-every-layout-2026-12-30-1089-make-native-and-p-code-sp6)
- [In-box classes: a bare name binds to the first library (2026-10-27, #2265)](in-box-classes-a-bare-name-binds-to-the-first-library.md#in-box-classes-a-bare-name-binds-to-the-first-library-2026-10-27-2265)
- [More bare names: StatusBar, Toolbar, TabStrip and ListView's collections (2026-11-14, #2265)](in-box-classes-a-bare-name-binds-to-the-first-library.md#more-bare-names-statusbar-toolbar-tabstrip-and-listviews-collections-2026-11-14-2265)
- [The other in-box libraries: MSComCtl2, TabDlg, MSMask, RichTextLib, MSComDlg, and Slider and ImageCombo (2026-11-15, #2265)](in-box-classes-a-bare-name-binds-to-the-first-library.md#the-other-in-box-libraries-mscomctl2-tabdlg-msmask-richtextlib-mscomdlg-and-slider-and-imagecombo-2026-11-15-2265)
- [A reference's LCID is lowercase hex, unpadded (2026-10-27, #2273)](a-references-lcid-is-lowercase-hex.md#a-references-lcid-is-lowercase-hex-unpadded-2026-10-27-2273)
- [A reference's path, and the line order a save writes (2026-10-27, #2274)](a-references-path-and-the-line-order-a-save-writes.md#a-references-path-and-the-line-order-a-save-writes-2026-10-27-2274)
- [In-box controls: the Slider (2026-10-27, #1091)](in-box-controls-the-slider.md#in-box-controls-the-slider-2026-10-27-1091)
- [The Slider's conversions, Enabled, SelectRange, Text and MousePointer (2026-11-23, #1091, SP6)](in-box-controls-the-slider.md#the-sliders-conversions-enabled-selectrange-text-and-mousepointer-2026-11-23-1091-sp6)
- [In-box controls: the UpDown (2026-10-27, #1093)](in-box-controls-the-updown.md#in-box-controls-the-updown-2026-10-27-1093)
- [The buddy's Change comes first wherever Value is assigned (2026-11-21, #2458, SP6)](in-box-controls-the-updown.md#the-buddys-change-comes-first-wherever-value-is-assigned-2026-11-21-2458-sp6)
- [In-box controls: the DTPicker (2026-10-27, #1094)](in-box-controls-the-dtpicker.md#in-box-controls-the-dtpicker-2026-10-27-1094)
- [What a Timer has at run time (2026-10-27, #801)](what-a-timer-has-at-run-time.md#what-a-timer-has-at-run-time-2026-10-27-801)
- [A Timer's methods, its Parent written, its other members, and a scroll bar's colours (2026-12-22, #7568, SP6)](what-a-timer-has-at-run-time.md#a-timers-methods-its-parent-written-its-other-members-and-a-scroll-bars-colours-2026-12-22-7568-sp6)
- [The hidden methods early-bound, `Set` on its scalars, `Parent` assigned, and a Timer in a UserControl (2026-12-22, #7704, SP6)](what-a-timer-has-at-run-time.md#the-hidden-methods-early-bound-set-on-its-scalars-parent-assigned-and-a-timer-in-a-usercontrol-2026-12-22-7704-sp6)
- [A hidden method's arguments, a property with empty parentheses, and `Set` through a bang (2026-12-22, #7704, SP6)](what-a-timer-has-at-run-time.md#a-hidden-methods-arguments-a-property-with-empty-parentheses-and-set-through-a-bang-2026-12-22-7704-sp6)
- [A tick that waits while the Timer is turned off (2026-12-24, #8328, `/make`, native and p-code, SP6)](what-a-timer-has-at-run-time.md#a-tick-that-waits-while-the-timer-is-turned-off-2026-12-24-8328-make-native-and-p-code-sp6)
- [`Parent` written by its bare name (2026-12-25, #7704, `/make`, native and p-code, SP6)](what-a-timer-has-at-run-time.md#parent-written-by-its-bare-name-2026-12-25-7704-make-native-and-p-code-sp6)
- [Where a Timer's icon draws in the designer, over or under a CommandButton (2026-12-08, #6536, design-time, IDE, SP6)](where-a-timers-icon-draws-in-the-designer.md#where-a-timers-icon-draws-in-the-designer-over-or-under-a-commandbutton-2026-12-08-6536-design-time-ide-sp6)
- [A watch and its context, in the IDE's Watches window (2026-10-27, #2290)](a-watch-and-its-context.md#a-watch-and-its-context-in-the-ides-watches-window-2026-10-27-2290)
- [View > Last Position (2026-11-21, #69, design-time, IDE, SP6)](view-last-position.md#view--last-position-2026-11-21-69-design-time-ide-sp6)
- [A closed code window, and a run (2026-11-21, #69, SP6)](view-last-position.md#a-closed-code-window-and-a-run-2026-11-21-69-sp6)
- [The rest of the edges, and the history's lifetime (2026-11-23, #69, SP6)](view-last-position.md#the-rest-of-the-edges-and-the-historys-lifetime-2026-11-23-69-sp6)
- [What Ctrl+F4 and a window's × close in the IDE, and which window has the keyboard then (2026-12-30, #9251, SP6)](what-ctrlf4-and-a-windows-x-close-in-the-ide.md#what-ctrlf4-and-a-windows--close-in-the-ide-and-which-window-has-the-keyboard-then-2026-12-30-9251-sp6)
- [Add Watch's Module and Procedure lists, for a property (2026-11-17, #4401)](a-watch-and-its-context.md#add-watchs-module-and-procedure-lists-for-a-property-2026-11-17-4401)
- [A watch scoped to one accessor, and a watch on (All Modules) (2026-11-17, #4401, #4452)](a-watch-and-its-context.md#a-watch-scoped-to-one-accessor-and-a-watch-on-all-modules-2026-11-17-4401-4452)
- [A watch scoped to another module, and the Watches window's row order (2026-11-17, #4481)](a-watch-and-its-context.md#a-watch-scoped-to-another-module-and-the-watches-windows-row-order-2026-11-17-4481)
- [Where Add Watch and Quick Watch start, by the caret (2026-12-24, #8397, IDE, SP6)](a-watch-and-its-context.md#where-add-watch-and-quick-watch-start-by-the-caret-2026-12-24-8397-ide-sp6)
- [The IDE's menus and dialogs while a program is stopped (2026-12-24, IDE, SP6)](the-vb6-ide-while-a-program-is-stopped.md#the-ides-menus-and-dialogs-while-a-program-is-stopped-2026-12-24-ide-sp6)
- [Set Next Statement from a Stop (2026-12-24, IDE, SP6)](the-vb6-ide-while-a-program-is-stopped.md#set-next-statement-from-a-stop-2026-12-24-ide-sp6)
- [Locals: rows over F5, a value typed in place, and strings with line breaks (2026-12-24, IDE, SP6)](the-vb6-ide-while-a-program-is-stopped.md#locals-rows-over-f5-a-value-typed-in-place-and-strings-with-line-breaks-2026-12-24-ide-sp6)
- [What Quick Watch looks at (2026-12-24, #8481, IDE, SP6)](a-watch-and-its-context.md#what-quick-watch-looks-at-2026-12-24-8481-ide-sp6)
- [Break When Value Is True, for each kind of value (2026-11-21, #869, IDE, SP6)](break-when-value-is-true.md#break-when-value-is-true-for-each-kind-of-value-2026-11-21-869-ide-sp6)
- [In-box controls: the MonthView (2026-10-27, #1095)](in-box-controls-the-monthview.md#in-box-controls-the-monthview-2026-10-27-1095)
- [Key events: KeyDown, KeyPress and KeyUp (2026-10-27, #2325)](key-events-keydown-keypress-and-keyup.md#key-events-keydown-keypress-and-keyup-2026-10-27-2325)
- [An open list with one dialog button (2026-11-17, #4418)](key-events-keydown-keypress-and-keyup.md#an-open-list-with-one-dialog-button-2026-11-17-4418)
- [The PictureBox and the scroll bars (2026-11-18, #2325)](key-events-keydown-keypress-and-keyup.md#the-picturebox-and-the-scroll-bars-2026-11-18-2325)
- [A form whose controls can't take the focus (2026-12-18, #7352, SP6)](key-events-keydown-keypress-and-keyup.md#a-form-whose-controls-cant-take-the-focus-2026-12-18-7352-make-native-and-p-code-sp6)
- [Keys with Shift, Ctrl and Alt, a held key, a combo's arrows, and a modal form opened by a key (2026-12-25, #8372, `/make`, native and p-code, SP6)](key-events-keydown-keypress-and-keyup.md#keys-with-shift-ctrl-and-alt-a-held-key-a-combos-arrows-and-a-modal-form-opened-by-a-key-2026-12-25-8372-make-native-and-p-code-sp6)
- [Modal forms, MDI children, more keys, and a form's menu (2026-12-18, #7386 and #7387, SP6)](key-events-keydown-keypress-and-keyup.md#modal-forms-mdi-children-more-keys-and-a-forms-menu-2026-12-18-7386-and-7387-make-native-and-p-code-sp6)
- [KeyPress for characters above 127, and what a handler types by changing KeyAscii (2026-12-23, #7939, `/make`, native and p-code, SP6)](key-events-keydown-keypress-and-keyup.md#keypress-for-characters-above-127-and-what-a-handler-types-by-changing-keyascii-2026-12-23-7939-make-native-and-p-code-sp6)
- [Characters above 127 typed in an MSFlexGrid (2026-12-25, #7866, `/make`, native and p-code, SP6)](key-events-keydown-keypress-and-keyup.md#characters-above-127-typed-in-an-msflexgrid-2026-12-25-7866-make-native-and-p-code-sp6)
- [KeyPress above 127 (2026-12-23, #7939, `/make`, native and p-code, SP6)](key-events-keydown-keypress-and-keyup.md#keypress-above-127-2026-12-23-7939-make-native-and-p-code-sp6)
- [Shift+Delete, Shift+Insert and the clipboard (2026-12-26, #9064, `/make`, native, SP6, real keys)](key-events-keydown-keypress-and-keyup.md#shiftdelete-shiftinsert-and-the-clipboard-2026-12-26-9064-make-native-sp6-real-keys)
- [KeyAscii changed for Space, Ctrl+A and a letter, outside a TextBox (2026-12-25, #8372, `/make`, native and p-code, SP6)](key-events-keydown-keypress-and-keyup.md#keyascii-changed-for-space-ctrla-and-a-letter-outside-a-textbox-2026-12-25-8372-make-native-and-p-code-sp6)
- [KeyPress on Japanese, Chinese and Korean Windows (2026-12-25, #8372, `/make`, native and p-code, SP6)](key-events-keydown-keypress-and-keyup.md#keypress-on-japanese-chinese-and-korean-windows-2026-12-25-8372-make-native-and-p-code-sp6)
- [Enter with KeyAscii changed, a list with check boxes, and the form's own KeyPress (2026-12-25, #8372, `/make`, native and p-code, SP6)](key-events-keydown-keypress-and-keyup.md#enter-with-keyascii-changed-a-list-with-check-boxes-and-the-forms-own-keypress-2026-12-25-8372-make-native-and-p-code-sp6)
- [Korean typed into a ComboBox and other controls (2026-12-29, #9219, `/make`, native, SP6, real keys)](key-events-keydown-keypress-and-keyup.md#korean-typed-into-a-combobox-and-other-controls-2026-12-29-9219-make-native-sp6-real-keys)
- [Enter and Escape in an open menu, beside a default and a Cancel button (2026-12-23, SP6)](a-menu-and-the-default-button.md#enter-and-escape-in-an-open-menu-beside-a-default-and-a-cancel-button-2026-12-23-sp6)
- [In-box controls: the ImageCombo (2026-10-27, #1092)](in-box-controls-the-imagecombo.md#in-box-controls-the-imagecombo-2026-10-27-1092)
- [In-box controls: the FlatScrollBar (2026-10-27, #1097)](in-box-controls-the-flatscrollbar.md#in-box-controls-the-flatscrollbar-2026-10-27-1097)
- [The FlatScrollBar's conversions, MousePointer, `[_Value]` and Refresh (2026-11-23, #1097, SP6)](in-box-controls-the-flatscrollbar.md#the-flatscrollbars-conversions-mousepointer-_value-and-refresh-2026-11-23-1097-sp6)
- [Orientation, Appearance, Arrows and MousePointer, MouseIcon, and Refresh with an argument (2026-12-22, #7588, SP6)](in-box-controls-the-flatscrollbar.md#orientation-appearance-arrows-and-mousepointer-mouseicon-and-refresh-with-an-argument-2026-12-22-7588-sp6)
- [MouseIcon given pictures, and a Long past Integer's range into the enumerated properties (2026-12-22, #7700, SP6)](in-box-controls-the-flatscrollbar.md#mouseicon-given-pictures-and-a-long-past-integers-range-into-the-enumerated-properties-2026-12-22-7700-sp6)
- [When a held arrow or track repeats (2026-12-25, #8932, SP6)](in-box-controls-the-flatscrollbar.md#when-a-held-arrow-or-track-repeats-2026-12-25-8932-sp6)
- [What a held scroll bar does when the pointer moves (2026-12-26, #8932, SP6)](in-box-controls-the-flatscrollbar.md#what-a-held-bar-does-when-the-pointer-moves-2026-12-26-8932-sp6)
- [A MsgBox or a modal form ends a hold (2026-12-26, #8932, SP6)](in-box-controls-the-flatscrollbar.md#a-box-ends-the-hold-2026-12-26-8932-sp6)
- [In-box controls: the Animation (2026-10-27, #1096)](in-box-controls-the-animation.md#in-box-controls-the-animation-2026-10-27-1096)
- [An Animation's largest and malformed clips (2026-12-07, #6471, SP6)](an-animations-largest-and-malformed-clips.md#an-animations-largest-and-malformed-clips-2026-12-07-6471-sp6)
- [The Forms collection (2026-10-28, #2496)](the-forms-collection.md#the-forms-collection-2026-10-28-2496)

- [A compare argument, and when it is checked](compare-argument-validation.md) — #881, supplied SP6 native/p-code measurements.
- [More locale identifiers, and Filter with 2 (2026-12-22, #7582, SP6)](compare-argument-validation.md#more-locale-identifiers-and-filter-with-2-2026-12-22-7582-sp6)
- [A locale identifier compares in its own locale (2026-12-22, #7689, `/make`, native and p-code, SP6)](compare-argument-validation.md#a-locale-identifier-compares-in-its-own-locale-2026-12-22-7689-make-native-and-p-code-sp6)
- [Which letters a search finds under a locale identifier, and what it replaces (2026-12-22, #7689, `/make`, native and p-code, SP6)](compare-argument-validation.md#which-letters-a-search-finds-under-a-locale-identifier-and-what-it-replaces-2026-12-22-7689-make-native-and-p-code-sp6)
- [Another 25 locale identifiers, and invalid ones with nothing to compare (2026-12-22, #7689, `/make`, native and p-code, SP6)](compare-argument-validation.md#another-25-locale-identifiers-and-invalid-ones-with-nothing-to-compare-2026-12-22-7689-make-native-and-p-code-sp6)
- [FormatNumber, FormatCurrency and FormatPercent (2026-10-28, #2515)](formatnumber-formatcurrency-and-formatpercent.md#formatnumber-formatcurrency-and-formatpercent-2026-10-28-2515)
- [FormatDateTime (2026-10-28, #2516)](formatdatetime.md#formatdatetime-2026-10-28-2516)
- [A long date pattern with an era (2026-11-14, #3946)](a-long-date-pattern-with-an-era.md#a-long-date-pattern-with-an-era-2026-11-14-3946)
- [LSet and RSet into a String (2026-10-28, #2517)](lset-and-rset-into-a-string.md#lset-and-rset-into-a-string-2026-10-28-2517)
- [Other targets and sources for `LSet` and `RSet`, and what doesn't compile (2026-12-25, #7579, `/make`, native and p-code, SP6)](lset-and-rset-into-a-string.md#other-targets-and-sources-for-lset-and-rset-and-what-doesnt-compile-2026-12-25-7579-make-native-and-p-code-sp6)
- [LSet between two user-defined types (2026-10-28, #2518)](lset-between-two-user-defined-types.md#lset-between-two-user-defined-types-2026-10-28-2518)
- [Fixed-length Strings (2026-11-15, #179)](fixed-length-strings.md#fixed-length-strings-2026-11-15-179)
- [Fixed-length Strings: arrays of them, the width and parameters (2026-11-19, #179)](fixed-length-strings.md#arrays-of-fixed-length-strings-the-width-and-parameters-2026-11-19-179)
- [Fixed-length Strings: arrays of them, more targets and parameters (2026-11-19, #179)](fixed-length-strings.md#arrays-of-fixed-length-strings-more-targets-and-parameters-2026-11-19-179)
- [What `Len` counts in a user-defined Type (2026-11-19, #179)](what-len-counts-in-a-user-defined-type.md#what-len-counts-in-a-user-defined-type-2026-11-19-179)
- [More `Len` fields, and `VBA.Len` of a Type (2026-11-19, #4924)](what-len-counts-in-a-user-defined-type.md#more-len-fields-and-vbalen-of-a-type-2026-11-19-4924)
- [LSet between UDTs: Alignment, the other types, and what doesn't compile (2026-11-16, #2518)](lset-between-two-user-defined-types.md#alignment-the-other-types-and-what-doesnt-compile-2026-11-16-2518)
- [LSet between UDTs: a `String * n` behind a Byte (2026-12-30, #9275)](lset-between-two-user-defined-types.md#a-string--n-behind-a-byte-2026-12-30-9275)
- [`LSet` within one Type that holds an object, and a control as the target (2026-12-25, #8404, `/make`, native and p-code, SP6)](lset-between-two-user-defined-types.md#lset-within-one-type-that-holds-an-object-and-a-control-as-the-target-2026-12-25-8404-make-native-and-p-code-sp6)
- [A nested user-defined type is a record of its own (2026-11-16, #2518)](a-nested-user-defined-type-is-a-record-of-its-own.md#a-nested-user-defined-type-is-a-record-of-its-own-2026-11-16-2518)
- [CallByName (2026-10-28, #2519)](callbyname.md#callbyname-2026-10-28-2519)
- [`Ambient.Palette` used as a value, compared with itself, and its other members (2026-12-22, #7699, SP6)](ambient-palette-as-a-value.md#ambientpalette-used-as-a-value-compared-with-itself-and-its-other-members-2026-12-22-7699-sp6)
- [Several Optional indexes, a ParamArray, an interface's default, and a Private setter (2026-12-22, #7580, SP6)](indexed-property-get-let-and-set-on-a-class.md#several-optional-indexes-a-paramarray-an-interfaces-default-and-a-private-setter-2026-12-22-7580-sp6)
- [An argument left out, wherever a program can use it (2026-12-23, #7995, `/make`, native and p-code, SP6)](an-argument-left-out-is-an-error-value.md#an-argument-left-out-wherever-a-program-can-use-it-2026-12-23-7995-make-native-and-p-code-sp6)
- [CVErr and the Error subtype (2026-10-28, #2520)](cverr-and-the-error-subtype.md#cverr-and-the-error-subtype-2026-10-28-2520)
- [The other conversions, and storing one into every type (2026-12-22, #7583, `/make`, native and p-code, and `/runexit`, SP6)](cverr-and-the-error-subtype.md#the-other-conversions-and-storing-one-into-every-type-2026-12-22-7583-make-native-and-p-code-and-runexit-sp6)
- [An Error value as a function's argument (2026-12-23, #7992, `/make`, native and p-code, SP6, and the IDE)](cverr-and-the-error-subtype.md#an-error-value-as-a-functions-argument-2026-12-23-7992-make-native-and-p-code-sp6-and-the-ide)
- [An Error value put into a control's property (2026-12-23, #7827, `/make`, native and p-code, SP6)](cverr-and-the-error-subtype.md#an-error-value-put-into-a-controls-property-2026-12-23-7827-make-native-and-p-code-sp6)
- [Reset and FileAttr (2026-10-28, #2521)](reset-and-fileattr.md#reset-and-fileattr-2026-10-28-2521)
- [An Input-mode file, and ReturnType's conversions (2026-11-16, #4145)](reset-and-fileattr.md#an-input-mode-file-and-returntypes-conversions-2026-11-16-4145)
- [Shell (2026-10-28, #2522)](shell.md#shell-2026-10-28-2522)
- [Shell: Every window style, and documents (2026-11-16, #4146)](shell.md#every-window-style-and-documents-2026-11-16-4146)
- [Pmt, FV, PV, NPer, IPmt, PPmt and Rate (2026-10-28, #2523)](pmt-fv-pv-nper-ipmt-ppmt-and-rate.md#pmt-fv-pv-nper-ipmt-ppmt-and-rate-2026-10-28-2523)
- [DDB, SLN and SYD (2026-10-28, #2524)](ddb-sln-and-syd.md#ddb-sln-and-syd-2026-10-28-2524)
- [NPV, IRR and MIRR (2026-10-28, #2525)](npv-irr-and-mirr.md#npv-irr-and-mirr-2026-10-28-2525)
- [The financial functions: arguments, domains and overflow (2026-11-19, #4883)](financial-functions-arguments-domains-and-overflow.md#the-financial-functions-arguments-domains-and-overflow-2026-11-19-4883)
- [Long schedules, DDB's base, MIRR's negative root, IPmt and PPmt at rate -1, and IRR's guess of 0 (2026-12-14, #4883)](financial-functions-arguments-domains-and-overflow.md#long-schedules-ddbs-base-mirrs-negative-root-ipmt-and-ppmt-at-rate--1-and-irrs-guess-of-0-2026-12-14-4883)
- [Partition (2026-10-28, #2526)](partition.md#partition-2026-10-28-2526)
- [Err.HelpFile, Err.HelpContext and Err.LastDllError (2026-10-28, #2527)](err-helpfile-err-helpcontext-and-err-lastdllerror.md#errhelpfile-errhelpcontext-and-errlastdllerror-2026-10-28-2527)
- [Erl: the line number an error reports (2026-10-28, #2528)](erl-the-line-number-an-error-reports.md#erl-the-line-number-an-error-reports-2026-10-28-2528)
- [A line number on a closing or middle line of a block (2026-10-28, #2529)](a-line-number-on-a-closing-or-middle-line-of-a-block.md#a-line-number-on-a-closing-or-middle-line-of-a-block-2026-10-28-2529)
- [A line number alone on the line before a closing line (2026-11-28, #5835, SP6)](a-line-number-on-a-closing-or-middle-line-of-a-block.md#a-line-number-alone-on-the-line-before-a-closing-line-2026-11-28-5835-sp6)
- [A colon after the number, a label, and a bare number on the line above (2026-12-25, #8529, `/make`, native and p-code, SP6)](a-line-number-on-a-closing-or-middle-line-of-a-block.md#a-colon-after-the-number-a-label-and-a-bare-number-on-the-line-above-2026-12-25-8529-make-native-and-p-code-sp6)
- [A bracketed name that starts with an underscore (2026-11-28, #5831, SP6)](a-bracketed-name-that-starts-with-an-underscore.md#a-bracketed-name-that-starts-with-an-underscore-2026-11-28-5831-sp6)
- [ObjPtr, StrPtr and VarPtr, by their relations (2026-10-28, #2622)](objptr-strptr-and-varptr-by-their-relations.md#objptr-strptr-and-varptr-by-their-relations-2026-10-28-2622)
- [The operand shapes and argument counts left (2026-12-22, #7577, SP6)](objptr-strptr-and-varptr-by-their-relations.md#the-operand-shapes-and-argument-counts-left-2026-12-22-7577-sp6)
- [Temporaries, wider elements, other Types, and whole arrays (2026-12-22, #7708, SP6)](objptr-strptr-and-varptr-by-their-relations.md#temporaries-wider-elements-other-types-and-whole-arrays-2026-12-22-7708-sp6)
- [A whole dynamic array, and a ByRef field while its record is assigned over (2026-12-25, #7708, `/make`, native and p-code, SP6)](objptr-strptr-and-varptr-by-their-relations.md#a-whole-dynamic-array-and-a-byref-field-while-its-record-is-assigned-over-2026-12-25-7708-make-native-and-p-code-sp6)
- [The Mid, Mid$, MidB and MidB$ statements (2026-10-28, #2623)](the-mid-mid-midb-and-midb-statements.md#the-mid-mid-midb-and-midb-statements-2026-10-28-2623)
- [A file number written with # inside a function (2026-10-28)](a-file-number-written-with-inside-a-function.md#a-file-number-written-with--inside-a-function-2026-10-28)
- [App.HelpFile, App.StartMode, App.TaskVisible and IMEStatus (2026-10-28, #2551)](app-helpfile-app-startmode-app-taskvisible-and-imestatus.md#apphelpfile-appstartmode-apptaskvisible-and-imestatus-2026-10-28-2551)
- [App's logging: StartLogging, LogEvent, LogMode and LogPath (2026-10-28, #2552)](app-s-logging-startlogging-logevent-logmode-and-logpath.md#apps-logging-startlogging-logevent-logmode-and-logpath-2026-10-28-2552)
- [LoadResString, LoadResData and LoadResPicture (2026-10-28, #2626)](loadresstring-loadresdata-and-loadrespicture.md#loadresstring-loadresdata-and-loadrespicture-2026-10-28-2626)
- [Icons, cursors, named arguments and languages (2026-11-14, #2626)](loadresstring-loadresdata-and-loadrespicture.md#icons-cursors-named-arguments-and-languages-2026-11-14-2626)
- [ErrObject as a declared type (2026-10-28, #2627)](errobject-as-a-declared-type.md#errobject-as-a-declared-type-2026-10-28-2627)
- [An Error value in Select Case, against every other kind (2026-10-28, #2520)](an-error-value-in-select-case-against-every-other-kind.md#an-error-value-in-select-case-against-every-other-kind-2026-10-28-2520)
- [Lock and Unlock (2026-10-28, #2553)](lock-and-unlock.md#lock-and-unlock-2026-10-28-2553)
- [Width # (2026-10-28, #2554)](width.md#width--2026-10-28-2554)
- [A class with VB_PredeclaredId = True (2026-10-28, #2555)](a-class-with-vb-predeclaredid-true.md#a-class-with-vb_predeclaredid--true-2026-10-28-2555)
- [A label on a closing or middle line of a block (2026-10-28, #2529)](a-label-on-a-closing-or-middle-line-of-a-block.md#a-label-on-a-closing-or-middle-line-of-a-block-2026-10-28-2529)
- [Me in the Locals window (2026-10-28, #2329)](me-in-the-locals-window.md#me-in-the-locals-window-2026-10-28-2329)
- [Object rows in the Locals window (2026-10-28, #2700)](object-rows-in-the-locals-window.md#object-rows-in-the-locals-window-2026-10-28-2700)
- [Arrays of a user-defined type, fixed strings and Enums in the Locals window (2026-12-24, IDE, SP6)](object-rows-in-the-locals-window.md#arrays-of-a-user-defined-type-fixed-strings-and-enums-in-the-locals-window-2026-12-24-ide-sp6)
- [A Font in the Locals and Watches windows (2026-12-22, #7571, IDE, SP6)](object-rows-in-the-locals-window.md#a-font-in-the-locals-and-watches-windows-2026-12-22-7571-ide-sp6)
- [List Members and Complete Word: Enter, Tab and Space (2026-11-04, #3056)](list-members-and-complete-word-enter-tab-and-space.md#list-members-and-complete-word-enter-tab-and-space-2026-11-04-3056)
- [Home, End and the page keys in VB6's list (2026-12-24, #8290, design-time, IDE, SP6)](list-members-and-complete-word-enter-tab-and-space.md#home-end-and-the-page-keys-in-vb6s-list-2026-12-24-8290-design-time-ide-sp6)
- [Find Next: where the next search starts (2026-11-21, #704, design-time, IDE, SP6)](find-next-where-the-next-search-starts.md#find-next-where-the-next-search-starts-2026-11-21-704-design-time-ide-sp6)
- [Direction Down, and Use Pattern Matching (2026-11-21, #704, SP6)](find-next-where-the-next-search-starts.md#direction-down-and-use-pattern-matching-2026-11-21-704-sp6)
- [Direction Up (2026-11-22, #704, SP6)](find-next-where-the-next-search-starts.md#direction-up-2026-11-22-704-sp6)
- [The wrap prompt's Yes and No (2026-11-22, #5307, SP6)](find-next-where-the-next-search-starts.md#the-wrap-prompts-yes-and-no-2026-11-22-5307-sp6)
- [Use Pattern Matching: the syntax, and what a match covers (2026-11-23, #5312, SP6)](find-next-where-the-next-search-starts.md#use-pattern-matching-the-syntax-and-what-a-match-covers-2026-11-23-5312-sp6)
- [Find Whole Word Only (2026-12-24, SP6)](find-next-where-the-next-search-starts.md#find-whole-word-only-2026-12-24-sp6)
- [The VB6 IDE's own windows: the designer's Tab, dialog keys and run mode (2026-11-16, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#the-vb6-ides-own-windows-the-designers-tab-dialog-keys-and-run-mode-2026-11-16-ide-sp6)
- [Tab in the form designer (2026-11-16, #3399, design-time, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#tab-in-the-form-designer-2026-11-16-3399-design-time-ide-sp6)
- [Find and Replace: their access keys (2026-11-16, #2738, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#find-and-replace-their-access-keys-2026-11-16-2738-ide-sp6)
- [The References dialog's title (2026-11-16, #1468, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#the-references-dialogs-title-2026-11-16-1468-ide-sp6)
- [The Menu Editor: its blank item, Next and the Shortcut list (2026-11-16, #4141, design-time, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#the-menu-editor-its-blank-item-next-and-the-shortcut-list-2026-11-16-4141-design-time-ide-sp6)
- [The Menu Editor's checks on a Name (2026-11-21, #853, design-time, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#the-menu-editors-checks-on-a-name-2026-11-21-853-design-time-ide-sp6)
- [Menu names the first probe left open (2026-11-23, #853, design-time, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#menu-names-the-first-probe-left-open-2026-11-23-853-design-time-ide-sp6)
- [The Menu Editor's access keys and Tab order (2026-11-16, #4142, design-time, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#the-menu-editors-access-keys-and-tab-order-2026-11-16-4142-design-time-ide-sp6)
- [Indent, Outdent and Ctrl+Tab in the code window (2026-11-21, #709, design-time, IDE, SP6)](indent-outdent-and-ctrl-tab-in-the-code-window.md#indent-outdent-and-ctrltab-in-the-code-window-2026-11-21-709-design-time-ide-sp6)
- [Which window an IDE dialog belongs to while a program runs (2026-11-16, #1297, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#which-window-an-ide-dialog-belongs-to-while-a-program-runs-2026-11-16-1297-ide-sp6)
- [A form's designer while a run is paused (2026-11-21, #870, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#a-forms-designer-while-a-run-is-paused-2026-11-21-870-ide-sp6)
- [The same while the program runs (2026-11-21, #870, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#the-same-while-the-program-runs-2026-11-21-870-ide-sp6)
- [Where the keyboard is after a run ends (2026-12-24, #8308, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#where-the-keyboard-is-after-a-run-ends-2026-12-24-8308-ide-sp6)
- [Where the keyboard is after a form is opened from the Project window (2026-12-24, #8390, IDE, SP6)](the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#where-the-keyboard-is-after-a-form-is-opened-from-the-project-window-2026-12-24-8390-ide-sp6)
- [Tab in the form designer: every control, in TabIndex order, and from a multiple selection (2026-11-16, #4211, design-time, IDE, SP6)](tab-in-the-form-designer-every-control.md#tab-in-the-form-designer-every-control-in-tabindex-order-and-from-a-multiple-selection-2026-11-16-4211-design-time-ide-sp6)
- [Long lines, line continuations and long expressions (2026-11-06, #3202)](long-lines-line-continuations-and-long-expressions.md#long-lines-line-continuations-and-long-expressions-2026-11-06-3202)
- [Nested `If` blocks (2026-11-06, #3210)](long-lines-line-continuations-and-long-expressions.md#nested-if-blocks-2026-11-06-3210)
- [A space before the dot inside a With, and a dot that starts a continued line (2026-12-25, #8529, `/make`, native and p-code, SP6)](a-space-before-the-dot-inside-a-with.md#a-space-before-the-dot-inside-a-with-and-a-dot-that-starts-a-continued-line-2026-12-25-8529-make-native-and-p-code-sp6)
- [`For Each` collections that vb6.exe refuses to compile (2026-11-06, #3213)](resume-next-into-a-block.md#for-each-collections-that-vb6exe-refuses-to-compile-2026-11-06-3213)
- [A String or Boolean counter, and a Variant one, with the header raising (2026-11-21, #984, SP6)](resume-next-into-a-block.md#a-string-or-boolean-counter-and-a-variant-one-with-the-header-raising-2026-11-21-984-sp6)
- [For Each over an object with no enumerator, and Exit For in a loop whose For Each raised (2026-12-14, #7006, `/make`, native and p-code, SP6)](resume-next-into-a-block.md#for-each-over-an-object-with-no-enumerator-and-exit-for-in-a-loop-whose-for-each-raised-2026-12-14-7006-make-native-and-p-code-sp6)
- [A counter the body changes, for every counter type, and a Variant left holding something else (2026-12-22, #7845, `/make`, native and p-code, SP6)](resume-next-into-a-block.md#a-counter-the-body-changes-for-every-counter-type-and-a-variant-left-holding-something-else-2026-12-22-7845-make-native-and-p-code-sp6)
- [An error in a one-line If under Resume Next (2026-12-26, #9036, `/make`, native and p-code, SP6)](resume-next-in-a-one-line-if.md#an-error-in-a-one-line-if-under-resume-next-2026-12-26-9036-make-native-and-p-code-sp6)
- [A `For Each` that raises under `Resume Next`: member chains, `With`, calls, late binding and intrinsics (2026-12-25, #7558, `/make`, native and p-code, SP6)](resume-next-into-a-block.md#a-for-each-that-raises-under-resume-next-member-chains-with-calls-late-binding-and-intrinsics-2026-12-25-7558-make-native-and-p-code-sp6)
- [A Public Type in a UserControl, and in an ActiveX project's modules (2026-11-20, #5042)](a-public-type-in-a-usercontrol-or-an-activex-project.md#a-public-type-in-a-usercontrol-and-in-an-activex-projects-modules-2026-11-20-5042)
- [A Public array in a class or a form, under /make and in the IDE (2026-11-08, #3335)](a-public-array-in-an-object-module.md#a-public-array-in-a-class-or-a-form-under-make-and-in-the-ide-2026-11-08-3335)
- [A Public Type in a class or a form (2026-11-20, #4907)](a-public-array-in-an-object-module.md#a-public-type-in-a-class-or-a-form-2026-11-20-4907)
- [`Print #` items with nothing between them, and a sign after `Spc` or `Tab` (2026-11-06, #3248)](sequential-files.md#print--items-with-nothing-between-them-and-a-sign-after-spc-or-tab-2026-11-06-3248)
- [A module's name line below the top of its file (2026-11-12, #3757)](a-modules-name-line-below-the-top-of-its-file.md#a-modules-name-line-below-the-top-of-its-file-2026-11-12-3757)
- [A module whose VB_Name isn't a legal name, or is taken (2026-12-09, #5623, `/make` and IDE, SP6)](a-modules-vb-name-that-isnt-a-legal-name.md#a-module-whose-vb_name-isnt-a-legal-name-or-is-taken-2026-12-09-5623-make-and-ide-sp6)
- [An undeclared name before a dot (2026-11-12, #3778)](an-undeclared-name-before-a-dot.md#an-undeclared-name-before-a-dot-2026-11-12-3778)
- [`Call` with empty parentheses (2026-11-12, #3779)](an-undeclared-name-before-a-dot.md#call-with-empty-parentheses-2026-11-12-3779)
- [A ReDim that declares its name (2026-11-16, #1495)](redim-that-declares-its-name.md#a-redim-that-declares-its-name-2026-11-16-1495)
- [Currency and Decimal overflow is error 6 (2026-11-16, #434)](currency-and-decimal-overflow-is-error-6.md#currency-and-decimal-overflow-is-error-6-2026-11-16-434)
- [Indexed Property Get, Let and Set on a class (2026-11-16, #177)](indexed-property-get-let-and-set-on-a-class.md#indexed-property-get-let-and-set-on-a-class-2026-11-16-177)
- [Named indexes, a Set with a ParamArray, and Friend accessors (2026-12-22, #7723, SP6)](indexed-property-get-let-and-set-on-a-class.md#named-indexes-a-set-with-a-paramarray-and-friend-accessors-2026-12-22-7723-sp6)
- [Members through an Object: one with no Let or Set, one that is hidden, and one that is not there (2026-12-23, #7910, SP6)](indexed-property-get-let-and-set-on-a-class.md#members-through-an-object-one-with-no-let-or-set-one-that-is-hidden-and-one-that-is-not-there-2026-12-23-7910-sp6)
- [Storing through a Get, by what it returns (2026-12-23, #7910, `/make`, native and p-code, SP6)](indexed-property-get-let-and-set-on-a-class.md#storing-through-a-get-by-what-it-returns-2026-12-23-7910-make-native-and-p-code-sp6)
- [A required index left out by name, and a ParamArray after the value (2026-12-24, #7580, `/make`, native and p-code, SP6)](indexed-property-get-let-and-set-on-a-class.md#a-required-index-left-out-by-name-and-a-paramarray-after-the-value-2026-12-24-7580-make-native-and-p-code-sp6)
- [An Optional index before a Property Let's or Set's value (2026-12-09, #6616, `/make`, native and p-code, SP6)](an-optional-index-before-a-property-lets-value.md#an-optional-index-before-a-property-lets-or-sets-value-2026-12-09-6616-make-native-and-p-code-sp6)
- [A Property Get and Let sharing an Optional index (2026-12-09, #6633, `/make`, native and p-code, SP6)](a-property-get-and-let-sharing-an-optional-index.md#a-property-get-and-let-sharing-an-optional-index-2026-12-09-6633-make-native-and-p-code-sp6)
- [SaveSetting from an IDE run, read by the made EXE, and back (2026-11-16, #4070)](savesetting-from-an-ide-run-read-by-the-made-exe.md#savesetting-from-an-ide-run-read-by-the-made-exe-and-back-2026-11-16-4070)
- [The Properties window's Font dialog: its controls, typed sizes and effects (2026-11-16, #4153, design-time, IDE, SP6)](the-properties-windows-font-dialog.md#the-properties-windows-font-dialog-its-controls-typed-sizes-and-effects-2026-11-16-4153-design-time-ide-sp6)
- [The Object Browser's library list: its order (2026-11-16, #4113, design-time, IDE, SP6)](the-object-browsers-library-list.md#the-object-browsers-library-list-its-order-2026-11-16-4113-design-time-ide-sp6)
- [A form's members in the Object Browser (2026-11-21, #1968, design-time, IDE, SP6)](the-object-browsers-library-list.md#a-forms-members-in-the-object-browser-2026-11-21-1968-design-time-ide-sp6)
- [The VB library's Form class (2026-11-22, #5293, design-time, IDE, SP6)](the-object-browsers-library-list.md#the-vb-librarys-form-class-2026-11-22-5293-design-time-ide-sp6)
- [A control array, menus, a UserControl and a class module in the Object Browser (2026-11-22, #1968, design-time, IDE, SP6)](the-object-browsers-library-list.md#a-control-array-menus-a-usercontrol-and-a-class-module-in-the-object-browser-2026-11-22-1968-design-time-ide-sp6)
- [The VB library's FileListBox class: its events, and the stubs the code window writes (2026-12-03, #164, design-time, IDE, SP6)](the-object-browsers-library-list.md#the-vb-librarys-filelistbox-class-its-events-and-the-stubs-the-code-window-writes-2026-12-03-164-design-time-ide-sp6)
- [The VB library's DirListBox and DriveListBox classes: their events, and the stubs the code window writes (2026-12-03, #164, design-time, IDE, SP6)](the-object-browsers-library-list.md#the-vb-librarys-dirlistbox-and-drivelistbox-classes-their-events-and-the-stubs-the-code-window-writes-2026-12-03-164-design-time-ide-sp6)
- [What VB6 lists for a project's PropertyPage (2026-12-25, #7573, IDE, SP6)](the-object-browsers-library-list.md#what-vb6-lists-for-a-projects-propertypage-2026-12-25-7573-ide-sp6)
- [A project's resource file in the Project Explorer (2026-12-25, #7453, IDE, SP6)](a-resource-file-in-the-project-explorer.md#a-projects-resource-file-in-the-project-explorer-2026-12-25-7453-ide-sp6)
- [Default and Cancel buttons (2026-11-17, #4371)](default-and-cancel-buttons.md#default-and-cancel-buttons-2026-11-17-4371)
- [The default border's pixels (2026-11-18, #4391)](default-and-cancel-buttons.md#the-default-borders-pixels-2026-11-18-4391)
- [A CommandButton's caption: where it sits, where it's clipped, and how it draws disabled (2026-11-20, #4551, #4586, SP6)](a-commandbuttons-caption-where-it-sits-and-how-it-draws-disabled.md#a-commandbuttons-caption-where-it-sits-where-its-clipped-and-how-it-draws-disabled-2026-11-20-4551-4586-sp6)
- [How a Label, CheckBox, OptionButton, Frame and TextBox draw disabled (2026-12-22, #7848, `/make`, native and p-code, SP6)](a-commandbuttons-caption-where-it-sits-and-how-it-draws-disabled.md#how-a-label-checkbox-optionbutton-frame-and-textbox-draw-disabled-2026-12-22-7848-make-native-and-p-code-sp6)
- [A CommandButton's Style: assigned from code, and painted in the designer (2026-11-21, #913, SP6)](a-commandbuttons-style-assigned-from-code-and-painted-in-the-designer.md#a-commandbuttons-style-assigned-from-code-and-painted-in-the-designer-2026-11-21-913-sp6)
- [A CommandButton's Value assigned False (2026-12-22, #8000, `/make`, native and p-code, SP6)](a-commandbuttons-style-assigned-from-code-and-painted-in-the-designer.md#a-commandbuttons-value-assigned-false-2026-12-22-8000-make-native-and-p-code-sp6)
- [A picture on a CommandButton (2026-12-25, #8896, `/make`, native and p-code, SP6)](pictures-and-long-captions-on-buttons.md#a-picture-on-a-commandbutton-2026-12-25-8896-make-native-and-p-code-sp6)
- [A caption too wide for its CommandButton, CheckBox or OptionButton (2026-12-25, #8893, #8892, `/make`, native and p-code, SP6)](pictures-and-long-captions-on-buttons.md#a-caption-too-wide-for-its-commandbutton-checkbox-or-optionbutton-2026-12-25-8893-8892-make-native-and-p-code-sp6)
- [What the IDE asks before replacing or dropping a file (2026-11-17, #2504, design-time, IDE, SP6)](what-the-ide-asks-before-replacing-or-dropping-a-file.md#what-the-ide-asks-before-replacing-or-dropping-a-file-2026-11-17-2504)
- [App.Path and App.EXEName under F5, and in the made exe (2026-11-17, #4504, SP6)](app-path-and-exename-under-f5-and-in-the-made-exe.md#apppath-and-appexename-under-f5-and-in-the-made-exe-2026-11-17-4504)
- [The CommonDialog: Color, HelpContext and Action conversions, control arrays and containers (2026-11-17, #4148, SP6)](in-box-controls-the-commondialog.md#color-helpcontext-and-action-conversions-control-arrays-and-containers-2026-11-17-4148)
- [The coordinate system: ScaleMode, Scale, ScaleX and ScaleY (2026-11-18, #990, SP6)](the-coordinate-system-scalemode-scale-scalex-and-scaley.md#the-coordinate-system-scalemode-scale-scalex-and-scaley-2026-11-18-990-sp6)
- [Centimetres and millimetres, to the last bit (2026-11-18, #990, SP6)](the-coordinate-system-scalemode-scale-scalex-and-scaley.md#centimetres-and-millimetres-to-the-last-bit-2026-11-18-990-sp6)
- [A control's size in a flipped scale, and Scale inside With (2026-11-18, #990, SP6)](the-coordinate-system-scalemode-scale-scalex-and-scaley.md#a-controls-size-in-a-flipped-scale-and-scale-inside-with-2026-11-18-990-sp6)
- [A UserControl's scale, late-bound Scale, and scales saved without extents (2026-11-18, #4693, SP6)](the-coordinate-system-scalemode-scale-scalex-and-scaley.md#a-usercontrols-scale-late-bound-scale-and-scales-saved-without-extents-2026-11-18-4693-sp6)
- [More of a UserControl's scale, exact centimetre readbacks, and late-bound and argument-count edges (2026-11-18, #4693, SP6)](the-coordinate-system-scalemode-scale-scalex-and-scaley.md#more-of-a-usercontrols-scale-exact-centimetre-readbacks-and-late-bound-and-argument-count-edges-2026-11-18-4693-sp6)
- [A PictureBox's scale after it's resized (2026-11-21, #4693, SP6)](the-coordinate-system-scalemode-scale-scalex-and-scaley.md#a-pictureboxs-scale-after-its-resized-2026-11-21-4693-sp6)
- [The last of #4693: a UserControl saved without extents, scale members through an Object, a Line after a mode change, argument counts, and drawing on a UserControl (2026-11-23, #4693, SP6)](the-coordinate-system-scalemode-scale-scalex-and-scaley.md#the-last-of-4693-a-usercontrol-saved-without-extents-scale-members-through-an-object-a-line-after-a-mode-change-argument-counts-and-drawing-on-a-usercontrol-2026-11-23-4693-sp6)
- [The drawing methods: Line, PSet, Circle, Cls and Point (2026-11-18, #988, SP6)](the-drawing-methods-line-pset-circle-cls-and-point.md#the-drawing-methods-line-pset-circle-cls-and-point-2026-11-18-988-sp6)
- [DrawMode, DrawStyle, FillStyle, where Point reads -1, and late-bound drawing (2026-11-21, #988, SP6)](the-drawing-methods-line-pset-circle-cls-and-point.md#drawmode-drawstyle-fillstyle-where-point-reads--1-and-late-bound-drawing-2026-11-21-988-sp6)
- [What's drawn past a form's edge is kept, and shows when the form grows (2026-12-22, #7862, `/make`, native and p-code, SP6)](the-drawing-methods-line-pset-circle-cls-and-point.md#whats-drawn-past-a-forms-edge-is-kept-and-shows-when-the-form-grows-2026-12-22-7862-make-native-and-p-code-sp6)
- [Circles, arcs, sectors and thick pens, pixel by pixel (2026-11-18, #988, SP6)](circles-arcs-sectors-and-thick-pens-pixel-by-pixel.md#circles-arcs-sectors-and-thick-pens-pixel-by-pixel-2026-11-18-988-sp6)
- [Pens, dashes, hatches and arcs, pixel by pixel (2026-12-25, #988, SP6)](pens-dashes-hatches-and-arcs-pixel-by-pixel.md)
- [A rounded Shape's corners (2026-11-21, #916, SP6)](a-rounded-shapes-corners.md#a-rounded-shapes-corners-2026-11-21-916-sp6)
- [A Shape's and a Line's defaults (2026-12-22, #8006, `/make`, native and p-code, SP6)](a-rounded-shapes-corners.md#a-shapes-and-a-lines-defaults-2026-12-22-8006-make-native-and-p-code-sp6)
- [A nonnumeric constant, or a member a container lacks, in an Enum (2026-11-18, #4745)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-nonnumeric-constant-or-a-member-a-container-lacks-2026-11-18-4745)
- [More arcs and sectors, and their fills, pixel by pixel (2026-11-19, #4771, SP6)](more-arcs-and-sectors-and-their-fills-pixel-by-pixel.md#more-arcs-and-sectors-and-their-fills-pixel-by-pixel-2026-11-19-4771-sp6)
- [What an Enum member's value and a Type's array bounds may name (2026-11-18, #4594, #4595, SP6)](what-an-enum-members-value-and-a-types-bounds-may-name.md#what-an-enum-members-value-and-a-types-array-bounds-may-name-2026-11-18-4594-4595-sp6)
- [A member after one that names a Const, read from another module (2026-11-18, #4614)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-member-after-one-that-names-a-const-read-from-another-module-2026-11-18-4614)
- [An Enum member naming a library constant the project also declares (2026-11-18, #4762)](what-an-enum-members-value-and-a-types-bounds-may-name.md#an-enum-member-naming-a-library-constant-the-project-also-declares-2026-11-18-4762)
- [A UserControl's Enum naming its own Private Const, and bracketed members (2026-12-15, #7130)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-usercontrols-enum-naming-its-own-private-const-2026-12-15-7130)
- [A UserControl's Enum naming a standard module's Public Const (2026-12-15, #7036)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-usercontrols-enum-naming-a-standard-modules-public-const-2026-12-15-7036)
- [A UserControl's Enum naming another module's names qualified, and its Enum members (2026-12-16, #7208)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-usercontrols-enum-naming-another-modules-names-qualified-and-its-enum-members-2026-12-16-7208)
- [A UserControl's Enum naming a library constant the project also declares (2026-12-16, #4914)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-usercontrols-enum-naming-a-library-constant-the-project-also-declares-2026-12-16-4914)
- [Object array fields in a Type (2026-11-18, #4596, SP6)](object-array-fields-in-a-type.md#object-array-fields-in-a-type-2026-11-18-4596-sp6)
- [Through a ByRef parameter, and which arrays a field takes (2026-12-24, #7697, `/make`, native and p-code, SP6)](object-array-fields-in-a-type.md#through-a-byref-parameter-and-which-arrays-a-field-takes-2026-12-24-7697-make-native-and-p-code-sp6)
- [A project class named `Control` (2026-12-24, #7697, `/make`, native and p-code, SP6)](object-array-fields-in-a-type.md#a-project-class-named-control-2026-12-24-7697-make-native-and-p-code-sp6)
- [With New, a default instance in its own Class_Initialize, and Set through members (2026-11-18, #4599 to #4607, SP6)](with-new-default-instances-and-set-through-members.md#with-new-a-default-instance-in-its-own-class_initialize-and-set-through-members-2026-11-18-4599-to-4607)
- [When the default member can't take the arguments (2026-11-18, #4747)](with-new-default-instances-and-set-through-members.md#when-the-default-member-cant-take-the-arguments-2026-11-18-4747)
- [`With New Form1`: when the form loads, and what `Forms` holds after `End With` (2026-12-22, #7121, `/make`, native and p-code, SP6)](with-new-default-instances-and-set-through-members.md#with-new-form1-when-the-form-loads-and-what-forms-holds-after-end-with-2026-12-22-7121-make-native-and-p-code-sp6)
- [A chain that starts at a Sub, or at a Function that needs an argument (2026-12-22, #7583, `/make`, native and p-code, SP6)](with-new-default-instances-and-set-through-members.md#a-chain-that-starts-at-a-sub-or-at-a-function-that-needs-an-argument-2026-12-22-7583-make-native-and-p-code-sp6)
- [A control's object property, `Set` through its form (2026-12-22, `/make`, native and p-code, and IDE, SP6)](with-new-default-instances-and-set-through-members.md#a-controls-object-property-set-through-its-form-2026-12-22-make-native-and-p-code-and-ide-sp6)
- [A Let through a default member that returns an object, and a Let of Nothing (2026-11-20, #4906, SP6)](a-let-through-an-object-returning-default-member.md#a-let-through-a-default-member-that-returns-an-object-and-a-let-of-nothing-2026-11-20-4906-sp6)
- [Arguments given to a built-in object (2026-12-14, #4906)](a-let-through-an-object-returning-default-member.md#arguments-given-to-a-built-in-object-2026-12-14-4906)
- [LoadPicture: which files load, and the errors for those that don't (2026-11-18, #4597, SP6)](loadpicture-file-kinds-and-file-errors.md#loadpicture-which-files-load-and-the-errors-for-those-that-dont-2026-11-18-4597-sp6)
- [SavePicture over a file that already exists (2026-11-23, #992, SP6)](loadpicture-file-kinds-and-file-errors.md#savepicture-over-a-file-that-already-exists-2026-11-23-992-sp6)
- [Image, and Picture = Image (2026-11-21, #991, SP6)](the-drawing-methods-line-pset-circle-cls-and-point.md#image-and-picture--image-2026-11-21-991-sp6)
- [An auto-made object is in its slot while its Class_Initialize runs (2026-11-18, #4605, SP6)](an-auto-made-object-is-in-its-slot-during-class-initialize.md#an-auto-made-object-is-in-its-slot-while-its-class_initialize-runs-2026-11-18-4605-sp6)
- [A PropertyBag at run time (2026-11-18, #4680, SP6)](a-propertybag-at-run-time.md#a-propertybag-at-run-time-2026-11-18-4680-sp6)
- [Rows #1368's rerun overturned: For Each's own error, a PropertyBag's read cursor, and Resume inside a block (2026-11-30, #5973, #5972, SP6)](rows-the-1368-rerun-overturned.md#rows-1368s-rerun-overturned-for-eachs-own-error-a-propertybags-read-cursor-and-resume-inside-a-block-2026-11-30-5973-5972-sp6)
- [A UserControl's own PropertyBag (2026-11-23, #4741, SP6)](a-usercontrols-own-propertybag.md#a-usercontrols-own-propertybag-2026-11-23-4741-sp6)
- [The order a form's save writes a project UserControl's instance in (2026-11-28, #5844, IDE, SP6)](a-usercontrols-own-propertybag.md#the-order-a-forms-save-writes-a-project-usercontrols-instance-in-2026-11-28-5844-ide-sp6)
- [A saved Font block written to a standalone PropertyBag (2026-12-22, #7585, `/make`, native and p-code, SP6)](a-usercontrols-own-propertybag.md#a-saved-font-block-written-to-a-standalone-propertybag-2026-12-22-7585-make-native-and-p-code-sp6)
- [What the IDE writes for each type, and the lines that point into the `.frx` (2026-12-25, #4741, IDE, SP6)](a-usercontrols-own-propertybag.md#what-the-ide-writes-for-each-type-and-the-lines-that-point-into-the-frx-2026-12-25-4741-ide-sp6)
- [The `Date` and `Time` statements (2026-11-18, #4681, SP6)](the-date-and-time-statements.md#the-date-and-time-statements-2026-11-18-4681-sp6)
- [`_NewEnum`, and a class that makes itself enumerable (2026-11-18, #4679, SP6)](collection.md#_newenum-and-a-class-that-makes-itself-enumerable-2026-11-18-4679-sp6)
- [A parameter or a function's result is held to its class too (2026-12-23, `/make`, native and p-code, SP6)](collection.md#a-parameter-or-a-functions-result-is-held-to-its-class-too-2026-12-23-make-native-and-p-code-sp6)
- [A Function's own name with an argument, once its result is set (2026-12-24, #7955, `/make`, native and p-code, SP6)](collection.md#a-functions-own-name-with-an-argument-once-its-result-is-set-2026-12-24-7955-make-native-and-p-code-sp6)
- [Pictures on the Clipboard: `GetData` and `SetData` (2026-11-18, #4682, SP6)](text-clipboard.md#pictures-getdata-and-setdata-2026-11-18-4682-sp6)
- [A form's As New instance is in its slot during Form_Initialize (2026-11-18, #4640, SP6)](an-auto-made-object-is-in-its-slot-during-class-initialize.md#a-forms-as-new-instance-is-in-its-slot-during-form_initialize-2026-11-18-4640-sp6)
- [Named arguments to a control's, a form's and a Collection's methods (2026-11-18, #1474, SP6)](named-arguments.md#named-arguments-to-a-controls-a-forms-and-a-collections-methods-2026-11-18-1474-sp6)
- [A named argument's value is the whole expression after `:=` (2026-11-19, #4851, SP6)](named-arguments.md#a-named-arguments-value-is-the-whole-expression-after--2026-11-19-4851-sp6)
- [Named arguments to the other control and form methods (2026-12-22, #7584, SP6)](named-arguments.md#named-arguments-to-the-other-control-and-form-methods-2026-12-22-7584-sp6)
- [Named arguments through `Me` and `With`, and to the Printer, a UserControl, an OLE container and an MDIForm (2026-12-22, #7723, SP6)](named-arguments.md#named-arguments-through-me-and-with-and-to-the-printer-a-usercontrol-an-ole-container-and-an-mdiform-2026-12-22-7723-sp6)
- [A non-String PathName, access denied, and programs that can't start (2026-11-18, #4406)](shell.md#a-non-string-pathname-access-denied-and-programs-that-cant-start-2026-11-18-4406)
- [Objects with a default member, and more programs that can't start (2026-12-22, #7583, `/make`, native and p-code, SP6)](shell.md#objects-with-a-default-member-and-more-programs-that-cant-start-2026-12-22-7583-make-native-and-p-code-sp6)
- [A variable declared above its Type, whose bounds name a Const (2026-11-18, #4734)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-variable-declared-above-its-type-2026-11-18-4734)
- [An HRESULT given to Err.Raise or Err.Number (2026-11-18, #4730, SP6)](an-hresult-given-to-err-raise-or-err-number.md#an-hresult-given-to-errraise-or-errnumber-2026-11-18-4730-sp6)
- [What a number that isn't a Long gives `Err.Raise`, `Error`, `Error$` and `String` (2026-12-23, #8116, `/make`, native and p-code, SP6)](an-hresult-given-to-err-raise-or-err-number.md#what-a-number-that-isnt-a-long-gives-errraise-error-error-and-string-2026-12-23-8116-make-native-and-p-code-sp6)
- [In the IDE too: the line break is in the description itself (2026-11-18, #4676, SP6)](errobject-as-a-declared-type.md#in-the-ide-too-the-line-break-is-in-the-description-itself-2026-11-18-4676-sp6)
- [A control's and a form's members through CallByName (2026-11-18, #4520)](callbyname.md#a-controls-and-a-forms-members-through-callbyname-2026-11-18-4520)
- [The other intrinsic controls, `VbSet`, and a form's own members through CallByName (2026-12-22, #7569, SP6)](callbyname.md#the-other-intrinsic-controls-vbset-and-a-forms-own-members-through-callbyname-2026-12-22-7569-sp6)
- [A control array's element, call type 3 on a method, and a property with parameters through CallByName (2026-12-22, #7723, SP6)](callbyname.md#a-control-arrays-element-call-type-3-on-a-method-and-a-property-with-parameters-through-callbyname-2026-12-22-7723-sp6)
- [Every name on every intrinsic control, through CallByName (2026-12-22, #7569, `/make`, native and p-code, SP6)](every-name-on-every-intrinsic-control-through-callbyname.md#every-name-on-every-intrinsic-control-through-callbyname-2026-12-22-7569-make-native-and-p-code-sp6)
- [True, Null and a date stored in a member through an object (2026-12-23, `/make`, SP6)](true-null-and-a-date-into-a-member-through-an-object.md#true-null-and-a-date-stored-in-a-member-through-an-object-2026-12-23-make-sp6)
- [A late-bound value: True is "-1", and Null is 13 (2026-12-22, #7569, `/make`, native and p-code, SP6)](every-name-on-every-intrinsic-control-through-callbyname.md#a-late-bound-value-true-is--1-and-null-is-13-2026-12-22-7569-make-native-and-p-code-sp6)
- [What Font takes (2026-12-23, #7569, `/make`, native and p-code, SP6)](every-name-on-every-intrinsic-control-through-callbyname.md#what-font-takes-2026-12-23-7569-make-native-and-p-code-sp6)
- [Call types 0 to 8 on a form's and a class's own members, and moving a control array's element (2026-12-22, #7569, `/make`, native and p-code, and IDE, SP6)](callbyname.md#call-types-0-to-8-on-a-forms-and-a-classs-own-members-and-moving-a-control-arrays-element-2026-12-22-7569-make-native-and-p-code-and-ide-sp6)
- [Every name a control's list leaves out, written and called, and the hidden methods (2026-12-22, #7569, `/make`, native and p-code, SP6)](callbyname.md#every-name-a-controls-list-leaves-out-written-and-called-and-the-hidden-methods-2026-12-22-7569-make-native-and-p-code-sp6)
- [Where `/make` puts its output: Path32, /outdir, a failed build, and an ActiveX DLL's registration (2026-11-18, #4538, #2503, SP6)](where-make-puts-its-output.md#where-make-puts-its-output-path32-outdir-a-failed-build-and-an-activex-dlls-registration-2026-11-18-4538-2503-sp6)
- [A path in `ExeName32` (2026-11-25, #5622, SP6)](where-make-puts-its-output.md#a-path-in-exename32-2026-11-25-5622-sp6)
- [What names the program, and a copy of the project file beside it (2026-12-09, #6647, #749, SP6)](where-make-puts-its-output.md#what-names-the-program-and-a-copy-of-the-project-file-beside-it-2026-12-09-6647-749-sp6)
- [Whether a rebuild of the same source changes the program's bytes (2026-12-10, #6666, SP6)](where-make-puts-its-output.md#whether-a-rebuild-of-the-same-source-changes-the-programs-bytes-2026-12-10-6666-sp6)
- [Copies HexIDE wrote, built by real `vb6.exe` (2026-12-09, #749, SP6)](where-make-puts-its-output.md#copies-hexide-wrote-built-by-real-vb6exe-2026-12-09-749-sp6)
- [Which settings make `/make` write the project file back, and an ActiveX EXE's and a control's extension (2026-12-12, #6680, #6654, SP6)](where-make-puts-its-output.md#which-settings-make-make-write-the-project-file-back-and-an-activex-exes-and-a-controls-extension-2026-12-12-6680-6654-sp6)
- [A program or a module named after a Windows device (2026-12-22, #5629, SP6)](where-make-puts-its-output.md#a-program-or-a-module-named-after-a-windows-device-2026-12-22-5629-sp6)
- [The `Date` and `Time` statements: the other value types, an object, and the date range (2026-11-18, #4733)](the-date-and-time-statements.md#the-other-value-types-an-object-and-the-date-range-2026-11-18-4733)
- [An object's default member, a control, and the value types left (2026-12-22, #7557, SP6)](the-date-and-time-statements.md#an-objects-default-member-a-control-and-the-value-types-left-2026-12-22-7557-sp6)
- [More controls, a form, Missing, odd-byte Strings, a Type, and VT codes VB6 never makes (2026-12-22, #7696, SP6)](the-date-and-time-statements.md#more-controls-a-form-missing-odd-byte-strings-a-type-and-vt-codes-vb6-never-makes-2026-12-22-7696-sp6)
- [The file lists, a VScrollBar, and default members that are a Sub or take an argument (2026-12-22, #7696, SP6)](the-date-and-time-statements.md#the-file-lists-a-vscrollbar-and-default-members-that-are-a-sub-or-take-an-argument-2026-12-22-7696-sp6)
- [Every intrinsic control, and a default member's kind (2026-12-23, #7696, `/make`, native and p-code, SP6)](the-date-and-time-statements.md#every-intrinsic-control-and-a-default-members-kind-2026-12-23-7696-make-native-and-p-code-sp6)
- [`Date$ =` and `Time$ =` read text by a rule of their own (2026-12-25, #8790, `/make`, native and p-code, SP6)](the-date-and-time-statements.md#date--and-time--read-text-by-a-rule-of-their-own-2026-12-25-8790-make-native-and-p-code-sp6)
- [A StdFont in a PropertyBag (2026-11-18, #4741)](a-propertybag-at-run-time.md#a-stdfont-in-a-bag-2026-11-18-4741)
- [When a StdFont takes its realized values (2026-11-20, #4741)](a-propertybag-at-run-time.md#when-a-stdfont-takes-its-realized-values-2026-11-20-4741)
- [Errors, defaults, argument counts, names, `Contents` and unpaired UTF-16 in a PropertyBag (2026-11-20, #4741)](a-propertybag-at-run-time.md#errors-defaults-argument-counts-names-contents-and-unpaired-utf-16-2026-11-20-4741)
- [Names, defaults and values the November rows left (2026-11-30, #4741)](a-propertybag-at-run-time.md#names-defaults-and-values-the-november-rows-left-2026-11-30-4741)
- [A picture with pixels, `Contents(n)` out of range, and a bag after a failed write (2026-11-30, #4741)](a-propertybag-at-run-time.md#a-picture-with-pixels-contentsn-out-of-range-and-a-bag-after-a-failed-write-2026-11-30-4741)
- [Arrays, other objects, more defaults, and font names (2026-12-25, #4741, `/make`, native and p-code, SP6)](a-propertybag-at-run-time.md#arrays-other-objects-more-defaults-and-font-names-2026-12-25-4741-make-native-and-p-code-sp6)
- [`Set` of a control into a variable of another class (2026-11-18, #1563)](a-forms-controls-collection-and-typeof-on-a-control.md#set-of-a-control-into-a-variable-of-another-class-2026-11-18-1563)
- [`Set` into an array's element of a control's or a form's type (2026-12-28, #9129, `/make`, native and p-code, SP6)](a-forms-controls-collection-and-typeof-on-a-control.md#set-into-an-arrays-element-of-a-controls-or-a-forms-type-2026-12-28-9129-make-native-and-p-code-sp6)
- [A free-standing StdFont's assignments (2026-11-18)](a-controls-font-object.md#a-free-standing-stdfonts-assignments-2026-11-18)
- [Every member written, on nine controls and a form, and `Set` to Nothing (2026-12-22, #7585, `/make`, native and p-code, SP6)](a-controls-font-object.md#every-member-written-on-nine-controls-and-a-form-and-set-to-nothing-2026-12-22-7585-make-native-and-p-code-sp6)
- [A ListView's Font, written at run time (2026-12-22, #7585, `/make`, native and p-code, and IDE, SP6)](a-controls-font-object.md#a-listviews-font-written-at-run-time-2026-12-22-7585-make-native-and-p-code-and-ide-sp6)
- [`Font.Size = 9` depends on the font (2026-12-23, #7585, `/make`, native and p-code, SP6)](a-controls-font-object.md#fontsize--9-depends-on-the-font-2026-12-23-7585-make-native-and-p-code-sp6)
- [Complete Word, a bare word, and the selected item (2026-11-19, #3613, design-time, IDE, SP6)](complete-word-a-bare-word-and-the-selected-item.md#complete-word-a-bare-word-and-the-selected-item-2026-11-19-3613-design-time-ide-sp6)
- [The completion list: when it opens by itself, what each key does with it open, and the Immediate window (2026-12-27, #8317, #8707, design-time, IDE, SP6)](the-completion-list-when-it-opens-and-what-each-key-does.md#the-completion-list-when-it-opens-by-itself-what-each-key-does-with-it-open-and-the-immediate-window-2026-12-27-8317-8707-design-time-ide-sp6)
- [PSet at DrawWidth 9, 11 and 12 (2026-11-19, #4841, SP6)](circles-arcs-sectors-and-thick-pens-pixel-by-pixel.md#pset-at-drawwidth-9-11-and-12-2026-11-19-4841-sp6)
- [When Paint is raised, on the console (2026-11-21, #991, SP6)](the-drawing-methods-line-pset-circle-cls-and-point.md#when-paint-is-raised-on-the-console-2026-11-21-991-sp6)
- [Refresh on each control: whose Paint it raises, and when the screen changes (2026-12-24, #8259)](refresh-on-each-control.md)
- [Marks past a PictureBox's edge, and its kept picture when it shrinks (2026-12-23, #7862, `/make`, native and p-code, SP6)](the-drawing-methods-line-pset-circle-cls-and-point.md#marks-past-a-pictureboxs-edge-and-its-kept-picture-when-it-shrinks-2026-12-23-7862-make-native-and-p-code-sp6)
- [Assigning BackColor over a drawing (2026-12-23, #7862, `/make`, native and p-code, SP6)](the-drawing-methods-line-pset-circle-cls-and-point.md#assigning-backcolor-over-a-drawing-2026-12-23-7862-make-native-and-p-code-sp6)
- [`Print` with no object, in a standard module and in a class (2026-12-22, #7583, `/make`, native and p-code, SP6)](print-with-no-object-in-a-module.md#print-with-no-object-in-a-standard-module-and-in-a-class-2026-12-22-7583-make-native-and-p-code-sp6)
- [What a form's saved TabIndexes become when it loads (2026-11-19, #4843, SP6, run time)](the-tabindex-a-new-or-pasted-control-takes.md#what-a-forms-saved-tabindexes-become-when-it-loads-2026-11-19-4843-sp6-run-time)
- [What a paste names a control, an array element included (2026-12-23, #1480, design-time, IDE, SP6)](the-tabindex-a-new-or-pasted-control-takes.md#what-a-paste-names-a-control-an-array-element-included-2026-12-23-1480-design-time-ide-sp6)
- [An array with a gap in it (2026-12-23, #1480, design-time, IDE, SP6)](the-tabindex-a-new-or-pasted-control-takes.md#an-array-with-a-gap-in-it-2026-12-23-1480-design-time-ide-sp6)
- [What VB6's designer selects after a cut or a Delete (2026-12-01, #6059, design-time, IDE, SP6)](what-vb6s-designer-selects-after-a-cut-or-a-delete.md#what-vb6s-designer-selects-after-a-cut-or-a-delete-2026-12-01-6059-design-time-ide-sp6)
- [A Public Type, and a variable in another module (2026-11-20, #4907)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-public-type-and-a-variable-in-another-module-2026-11-20-4907)
- [A member of an earlier Enum whose own value names a Const (2026-12-24, #8398, `/make`, native and p-code, SP6)](what-an-enum-members-value-and-a-types-bounds-may-name.md#a-member-of-an-earlier-enum-whose-own-value-names-a-const-2026-12-24-8398-make-native-and-p-code-sp6)
- [Format presence and RTF text (2026-11-20, #4955, SP6)](text-clipboard.md#format-presence-and-rtf-text-2026-11-20-4955-sp6)
- [Clipboard: another application's data, by GetFormat, GetText and GetData (2026-11-21, #5075, SP6)](text-clipboard.md#another-applications-data-getformat-gettext-and-getdata-2026-11-21-5075-sp6)
- [Five constructs VB6 builds that HexIDE's grammars refused (2026-11-28, #5831 to #5835, SP6)](five-constructs-vb6-builds-that-hexides-grammars-refused.md#five-constructs-vb6-builds-that-hexides-grammars-refused-2026-11-28-5831-to-5835-sp6)
- [What #5871's and #5875's constructs give when run (2026-11-30, SP6)](more-constructs-vb6-builds-that-hexides-grammars-refused.md#what-5871s-and-5875s-constructs-give-when-run-2026-11-30-sp6)
- [More constructs VB6 builds that HexIDE's grammars refused (2026-11-29, #5871 to #5875, SP6)](more-constructs-vb6-builds-that-hexides-grammars-refused.md#more-constructs-vb6-builds-that-hexides-grammars-refused-2026-11-29-5871-to-5875-sp6)
- [The single-argument and longer forms of #5832's call (2026-11-30, #5866, SP6)](five-constructs-vb6-builds-that-hexides-grammars-refused.md#the-single-argument-and-longer-forms-of-5832s-call-2026-11-30-5866-sp6)
- [Five more shapes of #5832's call (2026-12-12, #5866, `/make`, native and p-code, SP6)](five-constructs-vb6-builds-that-hexides-grammars-refused.md#five-more-shapes-of-5832s-call-2026-12-12-5866-make-native-and-p-code-sp6)
- [A With-relative chain as the first thing Print prints (2026-12-12, #6921, `/make`, native and p-code, SP6)](five-constructs-vb6-builds-that-hexides-grammars-refused.md#a-with-relative-chain-as-the-first-thing-print-prints-2026-12-12-6921-make-native-and-p-code-sp6)
- [What follows `Print` with no space, after a form, an object or `Me` (2026-12-14, #6926, `/make`, native and p-code, SP6)](five-constructs-vb6-builds-that-hexides-grammars-refused.md#what-follows-print-with-no-space-after-a-form-an-object-or-me-2026-12-14-6926-make-native-and-p-code-sp6)
- [A `Type` member named `Scale`, `Circle` or `PSet`, and its uses (2026-11-30, #5873, SP6)](more-constructs-vb6-builds-that-hexides-grammars-refused.md#a-type-member-named-scale-circle-or-pset-and-its-uses-2026-11-30-5873-sp6)
- [What the single-line `If` forms of #5872 do when run (2026-11-30, #5872, SP6)](more-constructs-vb6-builds-that-hexides-grammars-refused.md#what-the-single-line-if-forms-of-5872-do-when-run-2026-11-30-5872-sp6)
- [A name and a colon that aren't at the start of a line (2026-12-23, #7969)](line-continuations-and-statement-separators.md#a-name-and-a-colon-that-arent-at-the-start-of-a-line-2026-12-23-7969)
- [LoadPicture of no file: `""`, `vbNullString`, an empty Variant and the rest (2026-12-23, #7942, SP6)](loadpicture-file-kinds-and-file-errors.md#every-way-of-naming-no-file-2026-12-23-7942-sp6)
- [ReDim and Erase of what isn't an array (2026-12-23, #7913)](redim-and-erase-of-what-isnt-an-array.md#redim-and-erase-of-what-isnt-an-array-2026-12-23-7913)
- [Erase of an array that an element holds, and the order (2026-12-26, #9018, `/make`, native and p-code, SP6)](erase-of-an-array-in-an-element.md#erase-of-an-array-that-an-element-holds-and-the-order-2026-12-26-9018-make-native-and-p-code-sp6)
- [A form's saved client size, in whole pixels (2026-12-23, #8132, `/make`, native and p-code, SP6)](a-forms-saved-client-size-in-whole-pixels.md#a-forms-saved-client-size-in-whole-pixels-2026-12-23-8132-make-native-and-p-code-sp6)
- [Dragging a form's edge in the designer, with a menu bar and without (2026-12-24, #8376, design-time, IDE, SP6)](a-forms-saved-client-size-in-whole-pixels.md#dragging-a-forms-edge-in-the-designer-with-a-menu-bar-and-without-2026-12-24-8376-design-time-ide-sp6)
- [A form's saved place or size with a fraction: whole twips first, then whole pixels (2026-12-25, #7815, `/make`, native and p-code, SP6)](a-forms-saved-client-size-in-whole-pixels.md#a-forms-saved-place-or-size-with-a-fraction-whole-twips-first-then-whole-pixels-2026-12-25-7815-make-native-and-p-code-sp6)
- [A control's or form's number property has its declared type when it's read by name (2026-12-23, #8110, `/make`, native and p-code, SP6)](a-number-property-read-by-name-has-its-declared-type.md#a-controls-or-forms-number-property-has-its-declared-type-when-its-read-by-name-2026-12-23-8110-make-native-and-p-code-sp6)
- [An index on a variable that holds no object (2026-12-23, #8052, `/make`, native and p-code, SP6)](an-index-on-a-variable-that-holds-no-object.md#an-index-on-a-variable-that-holds-no-object-2026-12-23-8052-make-native-and-p-code-sp6)
- [Names a procedure or a variable can't have (2026-12-23)](names-a-procedure-or-a-variable-cant-have.md#names-a-procedure-or-a-variable-cant-have-2026-12-23)
- [A label on a statement inside a block (2026-12-23, #8047, SP6)](a-label-on-a-closing-or-middle-line-of-a-block.md#a-label-on-a-statement-inside-a-block-2026-12-23-8047-sp6)
- [When a `With`'s own object goes, if the `With` is left early (2026-12-23, #8047, SP6)](class_terminate-lifecycle.md#when-a-withs-own-object-goes-if-the-with-is-left-early-2026-12-23-8047-sp6)
- [The order a procedure's locals let go of their objects (2026-12-24, #8014, #7929, `/make`, native and p-code, SP6)](the-order-a-procedures-locals-let-go-of-their-objects.md#the-order-a-procedures-locals-let-go-of-their-objects-2026-12-24-8014-7929-make-native-and-p-code-sp6)
- [A `Class_Terminate` that changes the array being erased (2026-12-25, #7929, `/make`, native and p-code, SP6)](a-class_terminate-that-changes-the-array-being-erased.md#a-class_terminate-that-changes-the-array-being-erased-2026-12-25-7929-make-native-and-p-code-sp6)
- [A picture assigned without Set: Picture, Icon, MouseIcon and DragIcon (2026-12-23, #7928, `/make`, native and p-code, SP6)](a-picture-assigned-without-set.md#a-picture-assigned-without-set-2026-12-23-7928)
- [Text with a currency symbol (2026-12-23, #8231)](a-string-in-arithmetic.md#text-with-a-currency-symbol-2026-12-23-8231)
- [The order a statement evaluates its parts in (2026-12-24, #8271)](the-order-a-statement-evaluates-its-parts-in.md#the-order-a-statement-evaluates-its-parts-in-2026-12-24-8271)
- [An array reached through an object is a copy (2026-12-24, #7998, `/make`, native and p-code, SP6)](for-each-locks-its-array.md#an-array-reached-through-an-object-is-a-copy-2026-12-24-7998-make-native-and-p-code-sp6)
- [A class or a form with the name of a library's Enum (2026-12-24, #7994, #8266, `/make`, native and p-code, SP6)](enums.md#a-class-or-a-form-with-the-name-of-a-librarys-enum-2026-12-24-7994-8266-make-native-and-p-code-sp6)
- [Which words can be names, and for what (2026-12-28, #9148, #9149, `/make`, p-code, SP6)](which-words-can-be-names.md#which-words-can-be-names-and-for-what-2026-12-28-9148-9149-make-p-code-sp6)
- [When an argument that calls nothing is read (2026-12-24, #8271, `/make`, native and p-code, SP6)](the-order-a-statement-evaluates-its-parts-in.md#when-an-argument-that-calls-nothing-is-read-2026-12-24-8271-make-native-and-p-code-sp6)
- [With Doubles, the leftmost part is evaluated last (2026-12-24, #8271, `/make`, p-code, SP6)](the-order-a-statement-evaluates-its-parts-in.md#with-doubles-the-leftmost-part-is-evaluated-last-2026-12-24-8271-make-p-code-sp6)
- [A variable to the left of a call that changes it (2026-12-24, #8271, `/make`, p-code, SP6)](the-order-a-statement-evaluates-its-parts-in.md#a-variable-to-the-left-of-a-call-that-changes-it-2026-12-24-8271-make-p-code-sp6)
- [Where the expression stands decides too (2026-12-24, #8271, `/make`, p-code, SP6)](the-order-a-statement-evaluates-its-parts-in.md#where-the-expression-stands-decides-too-2026-12-24-8271-make-p-code-sp6)
- [An object's array really is copied (2026-12-24, #7998, `/make`, native and p-code, SP6)](for-each-locks-its-array.md#an-objects-array-really-is-copied-2026-12-24-7998-make-native-and-p-code-sp6)
- [A Shape's members at run time (2026-12-24, #8351, #8006, `/make`, native and p-code, SP6)](a-shapes-members-at-run-time.md)
- [What FileName and Pattern take, and where a relative one goes (2026-12-24, #8002, `/make`, native and p-code, SP6)](the-filesystem-controls-at-run-time.md#what-filename-and-pattern-take-and-where-a-relative-one-goes-2026-12-24-8002-make-native-and-p-code-sp6)
- [Where Mid, LSet and RSet write (2026-12-24, #8404, `/make`, native and p-code, SP6)](where-mid-lset-and-rset-write.md)
- [A variable handed to a default member as its index (2026-12-24, #8357, `/make`, native and p-code, SP6)](a-variable-handed-to-a-default-member-as-its-index.md#a-variable-handed-to-a-default-member-as-its-index-2026-12-24-8357-make-native-and-p-code-sp6)
- [An index that goes to what a member holds (2026-12-24, #8369, #8052, `/make`, native and p-code, SP6)](an-index-that-goes-to-what-a-member-holds.md#an-index-that-goes-to-what-a-member-holds-2026-12-24-8369-8052-make-native-and-p-code-sp6)
- [The order of Controls: windowed first, then windowless, in each container (2026-12-24, #8004, `/make`, native and p-code, SP6)](a-forms-controls-collection-and-typeof-on-a-control.md#the-order-of-controls-windowed-first-then-windowless-in-each-container-2026-12-24-8004-make-native-and-p-code-sp6)
- [What an object parameter or result takes (2026-12-23, #8229)](object-parameters-and-wrong-arguments-late-bound.md#what-an-object-parameter-or-result-takes-2026-12-23-8229)
- [Wrong arguments through an object variable (2026-12-23, #8230)](object-parameters-and-wrong-arguments-late-bound.md#wrong-arguments-through-an-object-variable-2026-12-23-8230)
- [An object handed over ByRef to a call that ends in an error (2026-12-30, #9286, `/make`, native and p-code, SP6)](object-parameters-and-wrong-arguments-late-bound.md#an-object-handed-over-byref-to-a-call-that-ends-in-an-error-2026-12-30-9286-make-native-and-p-code-sp6)
- [Every built-in over one grid of values (2026-12-23, /make, native and p-code, SP6)](every-built-in-over-one-grid-of-values.md#every-built-in-over-one-grid-of-values-2026-12-23-make-native-and-p-code-sp6)
- [Functions of one argument, over the grid (2026-12-23, /make, native and p-code, SP6)](every-function-of-one-argument.md#functions-of-one-argument-over-the-grid-2026-12-23-make-native-and-p-code-sp6)
- [String functions, Partition, RGB, Choose, IIf and Switch, over the grid (2026-12-23, /make, native and p-code, SP6)](every-string-function-over-the-grid.md#string-functions-partition-rgb-choose-iif-and-switch-over-the-grid-2026-12-23-make-native-and-p-code-sp6)
- [Date functions, over the grid (2026-12-23, /make, native and p-code, SP6)](every-date-function-over-the-grid.md#date-functions-over-the-grid-2026-12-23-make-native-and-p-code-sp6)
- [Operators, over the grid (2026-12-23, /make, native and p-code, SP6)](every-operator-over-the-grid.md#operators-over-the-grid-2026-12-23-make-native-and-p-code-sp6)
- [Financial functions, over the grid (2026-12-23, /make, native and p-code, SP6)](every-financial-function-over-the-grid.md#financial-functions-over-the-grid-2026-12-23-make-native-and-p-code-sp6)
- [Format, FormatNumber, FormatCurrency and FormatPercent, over the grid (2026-12-23, /make, native and p-code, SP6)](every-format-mask-over-the-grid.md#format-formatnumber-formatcurrency-and-formatpercent-over-the-grid-2026-12-23-make-native-and-p-code-sp6)
- [Round, over the grid (2026-12-23, /make, native and p-code, SP6)](round-over-the-grid.md#round-over-the-grid-2026-12-23-make-native-and-p-code-sp6)
- [Number masks over twenty numbers (2026-12-23, /make, native and p-code, SP6)](number-masks-over-twenty-numbers.md#number-masks-over-twenty-numbers-2026-12-23-make-native-and-p-code-sp6)
- [Typed variables, over the built-ins (2026-12-23, /make, native and p-code, SP6)](typed-variables-over-the-built-ins.md#typed-variables-over-the-built-ins-2026-12-23-make-native-and-p-code-sp6)
- [A Function's own name without a type (2026-12-26, #8985, `/make`, native and p-code, SP6)](a-functions-own-name-is-a-variant.md#a-functions-own-name-without-a-type-2026-12-26-8985-make-native-and-p-code-sp6)
- [`Len` and `LenB` of a Variant that isn't a variable (2026-12-26, #8986, `/make`, native and p-code, SP6)](a-functions-own-name-is-a-variant.md#len-and-lenb-of-a-variant-that-isnt-a-variable-2026-12-26-8986-make-native-and-p-code-sp6)
- [Every text function beside a number (2026-12-26, #8987, `/make`, native and p-code, SP6)](a-typed-selector-and-a-variant-one.md#every-text-function-beside-a-number-2026-12-26-8987-make-native-and-p-code-sp6)
- [An MSFlexGrid's Sort: the whole grid, a Compare's answers, and what moves with a row (2026-12-26, #9001, `/make`, native and p-code, SP6)](a-flexgrids-sort.md#an-msflexgrids-sort-the-whole-grid-a-compares-answers-and-what-moves-with-a-row-2026-12-26-9001-make-native-and-p-code-sp6)
- [A Property Let's and Set's index left out, in a class, a form and a module (2026-12-26, #7580, SP6)](property-setters-with-a-left-out-index-or-a-paramarray.md#an-index-left-out-in-a-class-a-form-and-a-module-2026-12-26-7580-make-native-and-p-code-sp6)
- [A ParamArray before a Property Let's or Set's value (2026-12-26, #7580, SP6)](property-setters-with-a-left-out-index-or-a-paramarray.md#a-paramarray-before-the-value-2026-12-26-7580-make-native-and-p-code-sp6)
- [A Private accessor beside a Public one (2026-12-26, #7580, SP6)](property-setters-with-a-left-out-index-or-a-paramarray.md#a-private-accessor-beside-a-public-one-2026-12-26-7580-make-native-and-p-code-sp6)
- [An interface's default member, by where the reference is kept (2026-12-24, #7580, SP6)](property-setters-with-a-left-out-index-or-a-paramarray.md#an-interfaces-default-member-by-where-the-reference-is-kept-2026-12-24-7580-make-native-and-p-code-sp6)
- [What a Variant holds after a failed read of an object's value (2026-12-26, #8992, SP6)](a-variant-after-a-failed-read.md#after-r--x-failed-by-where-x-comes-from-2026-12-26-8992-make-native-and-p-code-sp6)
- [Control library types by their short names: variables, parameters, results, Type fields and arrays (2026-12-26, #9008, `/make`, native and p-code, SP6)](control-library-types-by-their-short-names.md#control-library-types-by-their-short-names-variables-parameters-results-type-fields-and-arrays-2026-12-26-9008-make-native-and-p-code-sp6)
- [A procedure of your own named like a statement, such as `Kill` or `Load` (2026-12-25, #8845, `/make`, native and p-code, SP6)](a-procedure-of-your-own-named-like-a-statement.md#a-procedure-of-your-own-named-like-a-statement-such-as-kill-or-load-2026-12-25-8845-make-native-and-p-code-sp6)
- [A name of your own in front of a member of VBA's modules: `FileSystem.Kill`, `Math.Randomize` (2026-12-30, `/make`, native and p-code, SP6)](a-procedure-of-your-own-named-like-a-statement.md#a-name-of-your-own-in-front-of-a-member-of-vbas-modules-filesystemkill-mathrandomize-2026-12-30-make-native-and-p-code-sp6)
- [Every shape of a member, through an interface in an Object (2026-12-26, #7865, `/make`, native and p-code, SP6)](implements-and-interface-typed-variables.md#every-shape-of-a-member-through-an-interface-in-an-object-2026-12-26-7865-make-native-and-p-code-sp6)
- [A RichTextBox's text from code: events, the look of what's written, and its RTF (2026-12-26, #9004, `/make`, native and p-code, SP6)](a-richtextboxs-text-from-code.md#a-richtextboxs-text-from-code-events-the-look-of-whats-written-and-its-rtf-2026-12-26-9004-make-native-and-p-code-sp6)
- [How a RichTextBox reads and writes RTF, word by word (2026-12-27, #9089, `/make`, native and p-code, SP6)](how-a-richtextbox-reads-and-writes-rtf-word-by-word.md#how-a-richtextbox-reads-and-writes-rtf-word-by-word-2026-12-27-9089-make-native-and-p-code-sp6)
- [String, Val, Format and hexadecimal texts at the edges (2026-12-28, `/make`, p-code, SP6, en-GB)](string-val-and-format-at-the-edges.md#string-val-format-and-hexadecimal-texts-at-the-edges-2026-12-28-make-p-code-sp6-en-gb)
- [A name and a colon at the start of a line: a label or a statement? (2026-12-28, #9121, `/make`, native and p-code, SP6)](a-name-and-a-colon-at-the-start-of-a-line-label-or-statement.md#a-name-and-a-colon-at-the-start-of-a-line-a-label-or-a-statement-2026-12-28-9121-make-native-and-p-code-sp6)
- [`For Each v In v`, the array's own variable as the loop's (2026-12-25, #7998, `/make`, native and p-code, SP6)](for-each-locks-its-array.md#for-each-v-in-v-the-arrays-own-variable-as-the-loops-2026-12-25-7998-make-native-and-p-code-sp6)
- [A program's forms when Windows shuts down (2026-12-25, #8606, `/make`, native, SP6, on Windows 11)](a-programs-forms-when-windows-shuts-down.md#a-programs-forms-when-windows-shuts-down-2026-12-25-8606-make-native-sp6-on-windows-11)
- [Money, numbers and dates under thirty regional settings (2026-12-25, `/make`, native, SP6, on Windows 11)](money-numbers-and-dates-under-thirty-regional-settings.md#money-numbers-and-dates-under-thirty-regional-settings-2026-12-25-make-native-sp6-on-windows-11)
- [`Open`, and a file another program has open (2026-12-25, #8723)](open-and-a-file-another-program-has-open.md#open-and-a-file-another-program-has-open-2026-12-25-8723)
- [A loop that walks its own variable (2026-12-25, #7998, `/make`, native and p-code, SP6)](for-each-locks-its-array.md#a-loop-that-walks-its-own-variable-2026-12-25-7998-make-native-and-p-code-sp6)
- [A damaged or conflicted `.vbp` in the IDE and through `/make` (2026-12-25, #8508, IDE and `/make`, SP6)](a-damaged-or-conflicted-project-file.md#a-damaged-or-conflicted-vbp-in-the-ide-and-through-make-2026-12-25-8508-ide-and-make-sp6)
- [A Collection's item by bang or by index, and what may follow it (2026-12-25, #8821, #8369, `/make`, native and p-code, SP6)](a-collections-item-by-bang-or-index-and-what-follows-it.md#a-collections-item-by-bang-or-by-index-and-what-may-follow-it-2026-12-25-8821-8369-make-native-and-p-code-sp6)
- [`Len` and `LenB` of a Variant expression (2026-12-25, #8823, `/make`, native and p-code, SP6)](len-and-lenb-of-a-variant-expression.md#len-and-lenb-of-a-variant-expression-2026-12-25-8823-make-native-and-p-code-sp6)
- [`Print` with a first item in parentheses, as in `Debug.Print (x) = 3` (2026-12-25, `/make` and IDE, native and p-code, SP6)](print-with-a-first-item-in-parentheses.md#print-with-a-first-item-in-parentheses-as-in-debugprint-x--3-2026-12-25-make-and-ide-native-and-p-code-sp6)
- [`TypeOf x Is T` with another operator after it (2026-12-25, #8831, `/make`, native and p-code, SP6)](typeof-with-another-operator-after-it.md#typeof-x-is-t-with-another-operator-after-it-2026-12-25-8831-make-native-and-p-code-sp6)
- [Which expressions `Select Case` takes as typed, and which as Variants (2026-12-25, #8838, `/make`, native and p-code, SP6)](which-expressions-select-case-takes-as-typed.md#which-expressions-select-case-takes-as-typed-and-which-as-variants-2026-12-25-8838-make-native-and-p-code-sp6)
- [A TextBox's and a ComboBox's selection inside `Change` (2026-12-25, #8847, `/make`, native and p-code, SP6)](the-selection-inside-a-text-boxs-change.md#a-textboxs-and-a-comboboxs-selection-inside-change-2026-12-25-8847-make-native-and-p-code-sp6)
- [Numbers and labels above a block's closing line: jumps to them, and `Erl` (2026-12-25, #8739, `/make`, native and p-code, SP6)](numbers-and-labels-above-a-closing-line.md#numbers-and-labels-above-a-blocks-closing-line-jumps-to-them-and-erl-2026-12-25-8739-make-native-and-p-code-sp6)
- [An object whose default member gives Nothing, beside an operator (2026-12-25, #174, #8795, `/make`, native and p-code, SP6)](an-object-whose-default-member-gives-nothing.md#an-object-whose-default-member-gives-nothing-beside-an-operator-2026-12-25-174-8795-make-native-and-p-code-sp6)
- [The order in which the parts of an expression are evaluated (2026-12-25, `/make`, native and p-code, SP6)](the-order-in-which-an-expression-is-evaluated.md#the-order-in-which-the-parts-of-an-expression-are-evaluated-2026-12-25-make-native-and-p-code-sp6)
- [`Not` on an array: the test for an array without elements (2026-12-25, `/make`, native and p-code, SP6)](not-on-an-array.md#not-on-an-array-the-test-for-an-array-without-elements-2026-12-25-make-native-and-p-code-sp6)
- [`Val`, `CLng` and `CDbl` of hexadecimal and octal text (2026-12-25, `/make`, native and p-code, SP6)](val-of-hexadecimal-and-octal-text.md#val-clng-and-cdbl-of-hexadecimal-and-octal-text-2026-12-25-make-native-and-p-code-sp6)
- [A scroll bar's `Min` and `Max` that move its `Value`, and `Change` (2026-12-25, `/make`, native and p-code, SP6)](a-scroll-bars-min-and-max-that-move-its-value.md#a-scroll-bars-min-and-max-that-move-its-value-and-change-2026-12-25-make-native-and-p-code-sp6)
- [A RichTextBox, a MaskEdBox and an SSTab drawn inside a disabled Frame (2026-12-25, #7788, #8061, `/make`, native and p-code, SP6)](a-controls-enabled-inside-a-disabled-container.md#a-richtextbox-a-maskedbox-and-an-sstab-drawn-inside-a-disabled-frame-2026-12-25-7788-8061-make-native-and-p-code-sp6)
- [What a Function's object result hands on (2026-12-25, #174, #8795, `/make`, native and p-code, SP6)](a-functions-object-result.md#what-a-functions-object-result-hands-on-2026-12-25-174-8795-make-native-and-p-code-sp6)
- [`TypeOf` on Nothing is error 91 (2026-12-25, `/make`, native and p-code, SP6)](typeof-on-nothing.md#typeof-on-nothing-is-error-91-2026-12-25-make-native-and-p-code-sp6)
- [The constants of VB6's own `.ocx` controls (2026-12-25, `/make`, native and p-code, SP6)](the-constants-of-the-ocx-controls.md#the-constants-of-vb6s-own-ocx-controls-2026-12-25-make-native-and-p-code-sp6)
- [Null beside an array is error 13 (2026-12-25, `/make`, native and p-code, SP6)](null-beside-an-array.md#null-beside-an-array-is-error-13-2026-12-25-make-native-and-p-code-sp6)
- [`ReDim` on every kind of variable (2026-12-25, `/make`, native and p-code, SP6)](redim-on-every-kind-of-variable.md#redim-on-every-kind-of-variable-2026-12-25-make-native-and-p-code-sp6)
- [More texts read as a date, and the date functions at their edges (2026-12-25, `/make`, native and p-code, SP6)](more-texts-read-as-a-date.md#more-texts-read-as-a-date-and-the-date-functions-at-their-edges-2026-12-25-make-native-and-p-code-sp6)
- [A UserControl as the first tab stop of a form shown in its `Form_Load` (2026-12-25, `/make`, native and p-code, SP6)](a-usercontrol-as-the-first-tab-stop-of-a-form-shown-in-its-load.md#a-usercontrol-as-the-first-tab-stop-of-a-form-shown-in-its-form_load-2026-12-25-make-native-and-p-code-sp6)
- [Ctrl+. and Alt+Enter in the code window (2026-12-25, VB6's IDE 6.00.9782)](ctrl-period-and-alt-enter-in-the-code-window.md#ctrl-and-altenter-in-the-code-window-2026-12-25-vb6s-ide-6009782)
- [`Select Case` at its edges: errors in a Case, Bytes beside True, arrays, big numbers (2026-12-25, `/make`, native and p-code, SP6)](select-case-at-its-edges.md#select-case-at-its-edges-errors-in-a-case-bytes-beside-true-arrays-big-numbers-2026-12-25-make-native-and-p-code-sp6)
- [A Function's own name with an argument, inside the Function (2026-12-25, `/make`, native and p-code, SP6)](a-functions-own-name-with-an-argument.md#a-functions-own-name-with-an-argument-inside-the-function-2026-12-25-make-native-and-p-code-sp6)
- [`Print #` and `Write #` of an object (2026-12-25, `/make`, native and p-code, SP6)](print-and-write-an-object-to-a-file.md#print--and-write--of-an-object-2026-12-25-make-native-and-p-code-sp6)
- [An array's name with empty parentheses: `Sort a()`, `UBound(a())`, `Erase a()` (2026-12-26, `/make`, native and p-code, SP6)](an-arrays-name-with-empty-parentheses.md#an-arrays-name-with-empty-parentheses-sort-a-ubounda-erase-a-2026-12-26-make-native-and-p-code-sp6)
- [The end of February 1900 and 2100 (2026-12-26, `/make`, native and p-code, SP6)](the-end-of-february-1900-and-2100.md#the-end-of-february-1900-and-2100-2026-12-26-make-native-and-p-code-sp6)
- [`Len` and `LenB` of numbers, however they're reached, and of a Type (2026-12-26, `/make`, native and p-code, SP6)](len-and-lenb-of-numbers-and-of-a-type.md#len-and-lenb-of-numbers-however-theyre-reached-and-of-a-type-2026-12-26-make-native-and-p-code-sp6)
- [An ImageList's size when only one side is set, or a picture is another size (2026-12-26, `/make`, native and p-code, SP6)](an-imagelists-size-with-one-side-set.md#an-imagelists-size-when-only-one-side-is-set-or-a-picture-is-another-size-2026-12-26-make-native-and-p-code-sp6)
- [A disabled TreeView's selected node (2026-12-26, `/make`, native and p-code, SP6)](a-disabled-treeviews-selected-node.md#a-disabled-treeviews-selected-node-2026-12-26-make-native-and-p-code-sp6)
- [F5 with a statement outside any procedure (2026-12-26, #8702, the VB6 IDE, SP6)](f5-with-a-statement-outside-any-procedure.md#f5-with-a-statement-outside-any-procedure-2026-12-26-8702-the-vb6-ide-sp6)
- [A form saved with `ClientHeight = 0`, opened and saved again in the IDE (2026-12-26, #8533, SP6)](a-form-saved-with-no-height-in-the-ide.md#a-form-saved-with-clientheight--0-opened-and-saved-again-in-the-ide-2026-12-26-8533-sp6)
- [What's kept of a drawing: a smaller box, AutoRedraw off and on, a new BackColor, an Image whose box has gone (2026-12-26, `/make`, native and p-code, SP6)](what-is-kept-of-a-drawing.md#whats-kept-of-a-drawing-a-smaller-box-autoredraw-off-and-on-a-new-backcolor-an-image-whose-box-has-gone-2026-12-26-make-native-and-p-code-sp6)
- [Dividing by a Currency, to the last digit (2026-12-26, `/make`, native and p-code, SP6)](dividing-by-a-currency-to-the-last-digit.md#dividing-by-a-currency-to-the-last-digit-2026-12-26-make-native-and-p-code-sp6)
- [A Function that uses its own name inside itself, with an argument or a qualifier (2026-12-26, `/make`, native and p-code, SP6)](a-function-that-names-itself-with-an-argument.md#a-function-that-uses-its-own-name-inside-itself-with-an-argument-or-a-qualifier-2026-12-26-make-native-and-p-code-sp6)
- [`Str` of a Date or a Boolean: a space for a variable, none for anything else (2026-12-26, `/make`, native and p-code, SP6)](str-of-a-date-or-a-boolean-by-where-it-stands.md#str-of-a-date-or-a-boolean-a-space-for-a-variable-none-for-anything-else-2026-12-26-make-native-and-p-code-sp6)
- [Selecting a TreeView's hidden node by code opens the nodes above it (2026-12-26, `/make`, native and p-code, SP6)](selecting-a-hidden-treeview-node-by-code.md#selecting-a-treeviews-hidden-node-by-code-opens-the-nodes-above-it-2026-12-26-make-native-and-p-code-sp6)
- [A pressed check button in front of a Toolbar's button group (2026-12-26, `/make`, native and p-code, SP6)](a-pressed-check-button-in-front-of-a-toolbars-group.md#a-pressed-check-button-in-front-of-a-toolbars-button-group-2026-12-26-make-native-and-p-code-sp6)
- [An open ComboBox with the mouse and the keys mixed (2026-12-26, `/make`, native and p-code, SP6)](an-open-combobox-with-the-mouse-and-keys-mixed.md#an-open-combobox-with-the-mouse-and-the-keys-mixed-2026-12-26-make-native-and-p-code-sp6)
- [Empty brackets behind a Variant that holds an array: `For Each x In v()` (2026-12-26, `/make`, native and p-code, SP6)](empty-brackets-behind-a-variant-that-holds-an-array.md#empty-brackets-behind-a-variant-that-holds-an-array-for-each-x-in-v-2026-12-26-make-native-and-p-code-sp6)
- [A Double becomes text by way of 17 or 18 digits (2026-12-26, `/make`, native and p-code, SP6)](a-double-becomes-text-by-17-or-18-digits-first.md#a-double-becomes-text-by-way-of-17-or-18-digits-2026-12-26-make-native-and-p-code-sp6)
- [An MSFlexGrid's `Sort` with no rows selected (2026-12-26, #1099, `/make`, native and p-code, SP6)](a-flexgrids-sort-with-no-rows-selected.md#an-msflexgrids-sort-with-no-rows-selected-2026-12-26-1099-make-native-and-p-code-sp6)
- [A RichTextBox's SelChange from code, and the format of a text that follows an empty one (2026-12-26, #1100, `/make`, native and p-code, SP6)](a-richtextboxs-selchange-comes-only-when-the-selection-changes.md#a-richtextboxs-selchange-from-code-and-the-format-of-a-text-that-follows-an-empty-one-2026-12-26-1100-make-native-and-p-code-sp6)
- [App's OLE and unattended members: what each reads and what it takes (2026-12-28, #8842, `/make`, native and p-code, SP6)](app-s-ole-and-unattended-members-what-each-takes.md#apps-ole-and-unattended-members-what-each-reads-and-what-it-takes-2026-12-28-8842-make-native-and-p-code-sp6)
- [`Get` and `Put` with an array inside a Type, and a fixed array of `String * n` from a Random file (2026-12-28, #9144, #9145, #179, `/make`, native and p-code, SP6)](get-and-put-an-array-inside-a-type.md#get-and-put-with-an-array-inside-a-type-and-a-fixed-array-of-string--n-from-a-random-file-2026-12-28-9144-9145-179-make-native-and-p-code-sp6)
- [An object given ByRef: when the procedure works on a copy, and what the caller sees (2026-12-27, #8429, native and p-code, SP6)](an-object-given-byref-shared-or-a-copy.md#an-object-given-byref-when-the-procedure-works-on-a-copy-and-what-the-caller-sees-2026-12-27-8429-native-and-p-code-sp6)
- [Which events an assignment raises, on every built-in control (2026-12-28, #9117, `/make`, native and p-code, SP6)](which-events-an-assignment-raises-on-every-built-in-control.md#which-events-an-assignment-raises-on-every-built-in-control-2026-12-28-9117-make-native-and-p-code-sp6)
- [File names with a colon, and with other characters Windows refuses (2026-12-28, `/make`, native and p-code, SP6)](file-names-with-a-colon-and-other-characters-windows-refuses.md#file-names-with-a-colon-and-with-other-characters-windows-refuses-2026-12-28-make-native-and-p-code-sp6)
- [A project's texts on a Windows with another code page (2026-12-26, native, p-code and the IDE, SP6)](a-projects-texts-on-a-windows-with-another-code-page.md#a-projects-texts-on-a-windows-with-another-code-page-2026-12-26-native-p-code-and-the-ide-sp6)
- [Setting a standard control from code: which events run, and which numbers it refuses (2026-12-26, native and p-code, SP6)](setting-a-standard-control-from-code-events-and-refusals.md#setting-a-standard-control-from-code-which-events-run-and-which-numbers-it-refuses-2026-12-26-native-and-p-code-sp6)
- [More on the same rules (2026-12-29, native and p-code, SP6)](setting-a-standard-control-from-code-events-and-refusals.md#more-on-the-same-rules-2026-12-29-native-and-p-code-sp6)
- [What a class's default member gives, in 41 places (2026-12-28, #174, #4906, `/make`, native and p-code, SP6)](what-a-classs-default-member-gives-in-41-places.md#what-a-classs-default-member-gives-in-41-places-2026-12-28-174-4906-make-native-and-p-code-sp6)
- [`Err` while an error lets a statement's objects go (2026-12-26, p-code and native, SP6)](err-while-an-error-lets-a-statements-objects-go.md#err-while-an-error-lets-a-statements-objects-go-2026-12-26-p-code-and-native-sp6)
- [An event's parameter keeps its declared type (2026-12-26, #8990, `/make`, native and p-code, SP6)](an-events-parameter-keeps-its-declared-type.md#an-events-parameter-keeps-its-declared-type-2026-12-26-8990-make-native-and-p-code-sp6)
- [`For Each` and an item that doesn't fit its variable (2026-12-26, #9006, `/make`, native and p-code, SP6)](for-each-and-an-item-that-doesnt-fit-its-variable.md#for-each-and-an-item-that-doesnt-fit-its-variable-2026-12-26-9006-make-native-and-p-code-sp6)
- [Every file statement in every mode, and what a file number, a record and a width take (2026-12-28, #2554, `/make`, native and p-code, SP6)](every-file-statement-in-every-mode.md#every-file-statement-in-every-mode-and-what-a-file-number-a-record-and-a-width-take-2026-12-28-2554-make-native-and-p-code-sp6)
- [An MSFlexGrid with only its header, `Rows = 1`, keeps the header fixed (2026-12-26, native and p-code, SP6)](an-msflexgrid-with-only-its-header.md#an-msflexgrid-with-only-its-header-rows--1-keeps-the-header-fixed-2026-12-26-native-and-p-code-sp6)
- [`Forms.Add`, a form by its name (2026-12-28, `/make`, native and p-code, SP6)](forms-add-a-form-by-its-name.md#formsadd-a-form-by-its-name-2026-12-28-make-native-and-p-code-sp6)
- [A form whose `.frx` no longer fits its `.frm` (2026-12-26, the VB6 IDE and `/make`, SP6)](a-form-whose-frx-no-longer-fits-its-frm.md#a-form-whose-frx-no-longer-fits-its-frm-2026-12-26-the-vb6-ide-and-make-sp6)
- [An MSFlexGrid's lines, merged cells, wrapped text, `TopRow` in a short list and its scroll bars (2026-12-28, #9035, #9041, #9062, `/make`, native and p-code, SP6)](an-msflexgrids-lines-merged-cells-toprow-and-scroll-bars.md#an-msflexgrids-lines-merged-cells-wrapped-text-toprow-in-a-short-list-and-its-scroll-bars-2026-12-28-9035-9041-9062-make-native-and-p-code-sp6)
- [An MSFlexGrid's merged cells, scrolled, hidden, coloured, selected and clicked (2026-12-28, #9062, `/make`, native and p-code, SP6)](an-msflexgrids-merged-cells-scrolled-hidden-coloured-selected-and-clicked.md#an-msflexgrids-merged-cells-scrolled-hidden-coloured-selected-and-clicked-2026-12-28-9062-make-native-and-p-code-sp6)
- [A project group with a project that isn't there: what VB6 loads, and what its save writes (2026-12-27, VB6's IDE, SP6)](a-project-group-with-a-missing-project.md#a-project-group-with-a-project-that-isnt-there-what-vb6-loads-and-what-its-save-writes-2026-12-27-vb6s-ide-sp6)
- [An infinite Double, and one that is no number, as text and in functions (2026-12-26, `/make`, native and p-code, SP6)](an-infinite-double-as-text-and-in-functions.md#an-infinite-double-and-one-that-is-no-number-as-text-and-in-functions-2026-12-26-make-native-and-p-code-sp6)
- [`Input #`: dates between `#`s, and numbers with a type character (2026-12-28, #9140, `/make`, native and p-code, SP6)](input-dates-numbers-and-type-characters.md#input--dates-between-s-and-numbers-with-a-type-character-2026-12-28-9140-make-native-and-p-code-sp6)
- [Is, TypeOf, Set and For Each with Nothing, and with a Variant that holds no object (2026-12-27, native and p-code, SP6)](is-typeof-set-and-for-each-with-nothing-or-no-object.md#is-typeof-set-and-for-each-with-nothing-and-with-a-variant-that-holds-no-object-2026-12-27-native-and-p-code-sp6)
- [A control character given to `KeyAscii` (2026-12-26, `/make`, native and p-code, SP6)](a-control-character-given-to-keyascii.md#a-control-character-given-to-keyascii-2026-12-26-make-native-and-p-code-sp6)
- [A click on a TreeView's or ListView's label, and controls inside a UserControl (2026-12-28, #9128, `/make`, native and p-code, SP6)](a-click-on-a-label-and-controls-inside-a-usercontrol.md#a-click-on-a-treeviews-or-listviews-label-and-controls-inside-a-usercontrol-2026-12-28-9128-make-native-and-p-code-sp6)
- [The order of the lines in a `.frm`, and the case of a form's name (2026-12-27, VB6's IDE, SP6)](the-order-of-the-lines-in-a-frm-and-the-case-of-a-forms-name.md#the-order-of-the-lines-in-a-frm-and-the-case-of-a-forms-name-2026-12-27-vb6s-ide-sp6)
- [ListView: pictures, indexes, `FindItem`, removed items and the order of words (2026-12-28, #1085, `/make`, native and p-code, SP6)](listview-pictures-indexes-finditem-removed-items-and-the-order-of-words.md#listview-pictures-indexes-finditem-removed-items-and-the-order-of-words-2026-12-28-1085-make-native-and-p-code-sp6)
- [A ListView's rows and places with pictures of any size, and after its ImageList is swapped (2026-12-28, #1085, `/make`, native and p-code, SP6)](a-listviews-rows-and-places-with-pictures-of-any-size.md#a-listviews-rows-and-places-with-pictures-of-any-size-and-after-its-imagelist-is-swapped-2026-12-28-1085-make-native-and-p-code-sp6)
- [How a ListView scrolls: its bars, the keys, the wheel, `EnsureVisible`, and what `Top` and `HitTest` say then (2026-12-30, #9272, #1085, `/make`, native and p-code, SP6)](how-a-listview-scrolls-its-bars-the-keys-the-wheel-and-ensurevisible.md#how-a-listview-scrolls-its-bars-the-keys-the-wheel-ensurevisible-and-what-top-and-hittest-say-then-2026-12-30-9272-1085-make-native-and-p-code-sp6)
- [A Change handler that writes the text back (2026-12-26, native code with real keys, both builds by SelText, SP6)](a-change-handler-that-writes-the-text-back.md#a-change-handler-that-writes-the-text-back-2026-12-26-native-code-with-real-keys-both-builds-by-seltext-sp6)
- [MaskEdBox in code: any mask, a second mask, texts, prompts and `SelText` (2026-12-28, #1098, `/make`, native and p-code, SP6)](maskedbox-in-code-any-mask-prompts-and-seltext.md#maskedbox-in-code-any-mask-a-second-mask-texts-prompts-and-seltext-2026-12-28-1098-make-native-and-p-code-sp6)
- [The financial functions with odd arguments: 27 values in every place (2026-12-28, #4883, `/make`, native and p-code, SP6)](the-financial-functions-with-odd-arguments.md#the-financial-functions-with-odd-arguments-27-values-in-every-place-2026-12-28-4883-make-native-and-p-code-sp6)
- [`New StdPicture`, an ImageList's `ExtractIcon`, and the file of a saved icon (2026-12-28, #7121, #1081, #992, `/make`, native and p-code, SP6)](new-stdpicture-extracticon-and-a-saved-icon.md#new-stdpicture-an-imagelists-extracticon-and-the-file-of-a-saved-icon-2026-12-28-7121-1081-992-make-native-and-p-code-sp6)
- [`Object` and the Extender's other names on an add-on control (2026-12-27, `/make`, native and p-code, SP6)](object-and-the-extenders-other-names-on-an-add-on-control.md#object-and-the-extenders-other-names-on-an-add-on-control-2026-12-27-make-native-and-p-code-sp6)
- [Names a file can't have (2026-12-26, `/make`, native and p-code, SP6)](names-a-file-cant-have.md#names-a-file-cant-have-2026-12-26-make-native-and-p-code-sp6)
- [Several statements on one line under `On Error Resume Next` (2026-12-26, native and p-code, SP6)](several-statements-on-one-line-under-resume-next.md#several-statements-on-one-line-under-on-error-resume-next-2026-12-26-native-and-p-code-sp6)
- [A form whose `.frx` has another name (2026-12-27, #9088, IDE and `/make`, SP6)](a-form-whose-frx-has-another-name.md#a-form-whose-frx-has-another-name-2026-12-27-9088-ide-and-make-sp6)
- [StatusBar panels: indexes, `Panels.Add`, values and a removed panel (2026-12-28, #4882, `/make`, native and p-code, SP6)](statusbar-panels-indexes-add-and-values.md#statusbar-panels-indexes-panelsadd-values-and-a-removed-panel-2026-12-28-4882-make-native-and-p-code-sp6)
- [An element of a Variant's array in a class method's ParamArray (2026-12-28, #8271, SP6)](an-element-of-a-variants-array-in-a-class-methods-paramarray.md#an-element-of-a-variants-array-in-a-class-methods-paramarray-2026-12-28-8271-sp6)
- [A FileListBox's Pattern in the `.frx` (2026-12-27, #6731, IDE, SP6)](a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md#a-filelistboxs-pattern-in-the-frx-2026-12-27-6731-ide-sp6)
- [ImageList, `LoadPicture`, `SavePicture` and the picture properties: wrong values and files (2026-12-28, #7700, #4915, #4882, #992, #4603, #6489, `/make`, native and p-code, SP6)](imagelist-loadpicture-and-picture-properties-wrong-values.md#imagelist-loadpicture-savepicture-and-the-picture-properties-wrong-values-and-files-2026-12-28-7700-4915-4882-992-4603-6489-make-native-and-p-code-sp6)
- [`Print #` and `Write #` work out the whole list before they write (2026-12-29, `/make`, native and p-code, SP6)](print-and-write-to-a-file-work-out-the-whole-list-first.md#print--and-write--work-out-the-whole-list-before-they-write-2026-12-29-make-native-and-p-code-sp6)
- [A PropertyBag of the program's own: names, values and defaults (2026-12-28, #4741, `/make`, native and p-code, SP6)](a-propertybag-of-the-programs-own.md#a-propertybag-of-the-programs-own-names-values-and-defaults-2026-12-28-4741-make-native-and-p-code-sp6)
- [`Put` and `Get` of a Type with an array, an object or a locked array in it, and of fixed-length Strings in an array (2026-12-28, #4925, #179, `/make`, native and p-code, SP6)](put-and-get-of-a-type-with-an-array-an-object-or-a-locked-array.md#put-and-get-of-a-type-with-an-array-an-object-or-a-locked-array-in-it-and-of-fixed-length-strings-in-an-array-2026-12-28-4925-179-make-native-and-p-code-sp6)
- [`LoadResString`, `LoadResData` and `LoadResPicture` with odd names, types and languages (2026-12-28, #2626, `/make`, native and p-code, SP6)](loadresstring-loadresdata-and-loadrespicture-odd-names-and-languages.md#loadresstring-loadresdata-and-loadrespicture-with-odd-names-types-and-languages-2026-12-28-2626-make-native-and-p-code-sp6)
- [A RichTextBox on code pages 1252, 1251 and 932 (2026-12-27, native and p-code, SP6)](a-richtextbox-on-russian-and-japanese-windows.md#a-richtextbox-on-code-pages-1252-1251-and-932-2026-12-27-native-and-p-code-sp6)
- [What a RichTextBox keeps of RTF from Word and others (2026-12-27, native and p-code, SP6)](what-a-richtextbox-keeps-of-rtf-from-word-and-others.md#what-a-richtextbox-keeps-of-rtf-from-word-and-others-2026-12-27-native-and-p-code-sp6)
- [`RightToLeft` on a Hebrew or Arabic Windows: forms, controls and `Ambient` (2026-12-26, native and p-code, SP6)](righttoleft-on-a-hebrew-or-arabic-windows.md#righttoleft-on-a-hebrew-or-arabic-windows-forms-controls-and-ambient-2026-12-26-native-and-p-code-sp6)
- [Small answers: `$` on a function's name, `New`, pointers, `Err`, logging, `CallByName` and AutoSize (2026-12-28, #742, #7120, #7121, #7708, #2527, #2552, #991, #922, #993, `/make`, native and p-code, SP6)](small-answers-dollar-names-new-pointers-err-and-logging.md#small-answers--on-a-functions-name-new-pointers-err-logging-callbyname-and-autosize-2026-12-28-742-7120-7121-7708-2527-2552-991-922-993-make-native-and-p-code-sp6)
- [Very small boxes, and when `Resize` comes (2026-12-28, #9117, `/make`, native and p-code, SP6)](a-pictureboxs-scalewidth-and-scaleheight-by-size-and-border.md#very-small-boxes-and-when-resize-comes-2026-12-28-9117-make-native-and-p-code-sp6)
- [A form that Windows places: `StartUpPosition` 3 (2026-12-28, #9139, `/make`, native and p-code, SP6)](a-form-that-windows-places-startupposition-3.md#a-form-that-windows-places-startupposition-3-2026-12-28-9139-make-native-and-p-code-sp6)
- [Text compare: letters, their marks, and what a region changes (2026-12-28, #5105, `/make`, SP6)](text-compare-letters-marks-and-regions.md#text-compare-letters-their-marks-and-what-a-region-changes-2026-12-28-5105-make-sp6)
- [What a field of a Type takes and gives, in 33 statements (2026-12-28, #4925, #3924, #4906, `/make`, native and p-code, SP6)](what-a-field-of-a-type-takes-and-gives.md#what-a-field-of-a-type-takes-and-gives-in-33-statements-2026-12-28-4925-3924-4906-make-native-and-p-code-sp6)
- [A UserControl's saved fonts, pictures and long texts (2026-12-28, #9147, #4741, SP6)](a-usercontrols-saved-fonts-pictures-and-texts.md#a-usercontrols-saved-fonts-pictures-and-long-texts-2026-12-28-9147-4741-sp6)
- [A placed UserControl's members, beside a PictureBox's, and whose they are (2026-12-28, #9090, `/make`, native and p-code, SP6)](a-placed-usercontrols-members-and-whose-they-are.md#a-placed-usercontrols-members-beside-a-pictureboxs-and-whose-they-are-2026-12-28-9090-make-native-and-p-code-sp6)
- [Which dates VB6 writes and reads back in Chinese regions (2026-12-27, `/make`, native and p-code, SP6)](dates-written-and-read-in-chinese-regions.md#which-dates-vb6-writes-and-reads-back-in-chinese-regions-2026-12-27-make-native-and-p-code-sp6)
- [A table row of a RichTextBox has at most 32 cells (2026-12-29, `/make`, native and p-code, SP6)](a-table-row-of-a-richtextbox-has-at-most-32-cells.md#a-table-row-of-a-richtextbox-has-at-most-32-cells-2026-12-29-make-native-and-p-code-sp6)
- [A default member that gives an object, where a value is wanted (2026-12-29, `/make`, native and p-code, SP6)](a-default-member-that-gives-an-object-where-a-value-is-wanted.md#a-default-member-that-gives-an-object-where-a-value-is-wanted-2026-12-29-make-native-and-p-code-sp6)
- [The names an add-on control has, and every other is 438 (2026-12-29, `/make`, native and p-code, SP6)](the-names-an-add-on-control-has-and-every-other-is-438.md#the-names-an-add-on-control-has-and-every-other-is-438-2026-12-29-make-native-and-p-code-sp6)
- [A Tag is a Variant, and it goes with the item, not with the control (2026-12-26, #8913, `/make`, native and p-code, SP6)](which-values-the-common-controls-take.md#a-tag-is-a-variant-and-it-goes-with-the-item-not-with-the-control-2026-12-26-8913-make-native-and-p-code-sp6)
- [The key of a Panel, a Tab and a Button (2026-12-26, #8913, `/make`, native and p-code, SP6)](which-values-the-common-controls-take.md#the-key-of-a-panel-a-tab-and-a-button-2026-12-26-8913-make-native-and-p-code-sp6)
- [How a length in twips is rounded (2026-12-26, #8913, `/make`, native and p-code, SP6)](which-values-the-common-controls-take.md#how-a-length-in-twips-is-rounded-2026-12-26-8913-make-native-and-p-code-sp6)
- [A cursor that inverts, in an ImageList (2026-12-26, #8962, `/make`, native and p-code, SP6)](in-box-controls-the-imagelist.md#a-cursor-that-inverts-in-an-imagelist-2026-12-26-8962-make-native-and-p-code-sp6)
- [A grid of one column with many rows, in a form file (2026-12-26, #8913, `/make`, native, SP6)](in-box-controls-the-msflexgrid.md#a-grid-of-one-column-with-many-rows-in-a-form-file-2026-12-26-8913-make-native-sp6)
- [MaskEdBox: AutoTab, what it shows without the focus, leaving it, and its other members in code (2026-12-30, #1098, `/make`, native and p-code, SP6)](maskedbox-autotab-format-and-leaving-it.md#maskedbox-autotab-what-it-shows-without-the-focus-leaving-it-and-its-other-members-in-code-2026-12-30-1098-make-native-and-p-code-sp6)
