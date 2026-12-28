# HexIDE VB6 Interpreter — Gap Catalogue

> Generated 2026-08-03 by a multi-agent audit (73 agents: 14 interpreter-code-slice discoverers + 2 doc-wall
> miners → consolidate/dedup → **one verifier per claim** → synthesis). Scope: the in-process tree-walking
> interpreter only (`IDE/HexIDE.Runtime/Interpreter/`). Fidelity method: `docs/vb6-fidelity-oracle/README.md`. This file
> is the documented home for the interpreter's gaps — it discharges the spec's "every wall is documented" rule.
> The **positive counterpart** — every VB6 construct, function, operator, keyword and constant with its current
> support level — is [`MISSING_LANGUAGE.md`](MISSING_LANGUAGE.md). This file owns *why* something is missing and
> what kind of limit it is; that one owns *what runs*. Do not restate this file's classifications there.
> The interpreter is **approximation-only** by design; the *Walled off* items are the permanent line where a
> real language engine or compiler backend takes over, not oversights.

**Corrections applied after the audit (things the audit got slightly wrong):**
- **Placed UserControls are partial (#1631 parts A–C):** extender availability and focus/key routing are
  implemented. The container reads the attached instance through the extender's Object property. A placement
  without an attached instance still refuses Object ([#6916](https://github.com/hexide-io/HexIDE/issues/6916),
  [oracle PR #6559](https://github.com/hexide-io/HexIDE/pull/6559)). Late-bound reads and statement calls from
  the container through the extender's Object raise 438 for missing, Private and Friend members, following the
  rule measured for an Object assigned from the placed control ([oracle](vb6-fidelity-oracle/a-form-using-a-project-usercontrols-own-members-and-events.md)).
  Placed instances share the program interpreter and event queue. Their own context currently supplies
  AccessKeys and the measured Ambient reads
  ([#4149](https://github.com/hexide-io/HexIDE/issues/4149), [#7581](https://github.com/hexide-io/HexIDE/issues/7581)).
  The designer (`SpawnComponentsForDesigner`), property-page editor and form preview do not attach a UserControl
  interpreter: design-time ReadProperties/Show and build-time callbacks remain unavailable. Runtime UserMode is True
  and ShowHatching False. A UserControl's .ctl constituent reads the host UserControl's colours and Font, and one
  on an SSTab page, in a Toolbar on an ordinary form, or placed directly in a ControlContainer on a form reads
  the form's. An MDIForm Toolbar supplies the MDIForm's BackColor, ForeColor &H80000008 and MS Sans Serif 8.25.
  UIDead reads False in both Toolbars and in the ControlContainer placement. Palette is a Picture with Handle 0.
  A direct hPal read raises -2147467259. Reads of hPal through an Object, hPal writes, Render and TypeOf with other
  types still refuse. UIDead still refuses inside another UserControl's .ctl or on an SSTab page. RightToLeft
  still refuses there, in Toolbars and in the ControlContainer placement. LocaleID, MessageReflect,
  SupportsMnemonics, ShowGrabHandles and ShowHatching still refuse in the MDIForm Toolbar and the ControlContainer
  placement, which also refuses DisplayAsDefault. A child in a Frame inside the holder, a holder inside a Frame,
  and a holder in another UserControl's .ctl still refuse Ambient reads
  ([#7699](https://github.com/hexide-io/HexIDE/issues/7699)).
  RightToLeft on a right-to-left form still refuses ([#7589](https://github.com/hexide-io/HexIDE/issues/7589)).
  On the hosts where it was measured, LocaleID reads 1033 whatever the user locale ([#4266](https://github.com/hexide-io/HexIDE/issues/4266)).
  It refuses where the system locale or an interface language differs from US English, or off Windows, because
  which of those VB6 follows is unmeasured ([#7699](https://github.com/hexide-io/HexIDE/issues/7699)). A refusal or error raised while a form loads its
  UserControls is reported as any event's is (#4266). Form BackColor/ForeColor changes now raise synchronous AmbientChanged only when the colour changes;
  Font assignments (including unchanged values and shared Font mutations) raise "Font", in file order, during
  Form_Load too, without Paint. PictureBox- and Frame-hosted UserControls read the form's ambients and are notified with the rest (both measured)
  ([#4448 measured table](https://github.com/hexide-io/HexIDE/issues/4448), oracle PR #4630).
  A UserControl's own members, bare and behind `UserControl.`, are measured ([members page](vb6-fidelity-oracle/a-usercontrols-own-members.md)); the rest of VB6's list is refused by name. Part C supplies Container assignment and Count, bottom Align, transparent BackStyle, and measured focus/lifecycle ordering. Align assignments other than 2, ContainedControls operations other than Count, and UserControl property saving are still refused. Unmeasured conversions of
  AccessKeys are explicitly refused, rather than assigned invented VB6 semantics. [#7123](https://github.com/hexide-io/HexIDE/issues/7123)
  tracks the runtime refusals for UserControl members and the unsupported Container and Align assignments.
  [#4337](https://github.com/hexide-io/HexIDE/issues/4337) attaches runtime-loaded array elements, defers
  Show, and includes them in index-ordered form teardown. [#6800](https://github.com/hexide-io/HexIDE/issues/6800)
  runs the live template's WriteProperties, then the new element's Initialize, ReadProperties and Resize.
  The new element starts hidden and copies the template's live geometry before Resize.
  Standalone element Unload runs Hide for the shown element, then Terminate, then the inner UserControls' teardown.
  An element left hidden runs Terminate alone. An element made visible in Form_Load and unloaded before Show also
  runs Terminate alone ([#7710 measurements](vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md#an-element-shown-and-unloaded-before-its-form-shows-2026-12-22-7710-sp6)).
  Unload raises no WriteProperties
  ([#7560 measurements](vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md#unloading-an-element-on-its-own-2026-12-22-7560-sp6)).
  See [MISSING_LANGUAGE.md](MISSING_LANGUAGE.md) for the limits of the Load PropertyBag.
  [#6584](https://github.com/hexide-io/HexIDE/issues/6584) resolves nested project UserControls on project open
  and `.ctl` rereads. They start, show and terminate in the measured order and deliver events to the outer
  UserControl ([oracle](vb6-fidelity-oracle/a-usercontrol-inside-another-and-its-events.md)). Cyclic placements
  are carried at the back edge and refuse at run time. HexIDE limits nesting across files to 24 UserControl
  levels and to 10,000 controls made by expanding project UserControls per form or UserControl. Each copy counts
  its own ordinary controls and its nested copies. Rereads also count the affected placements already loaded in
  the project. A placement beyond either limit is carried for save and refused at run time. When a reread's
  ordinary controls alone exceed an ancestor's budget, the edited definition keeps them and the oversized
  expansion refuses at run time. VB6's limits across files are unmeasured. A loaded outer array element
  starts its inner controls from their saved `.ctl` properties and shows them before its own Show. On form
  unload the inner controls run Hide and Terminate after the outer control terminates, with their events
  disconnected. [#6685 oracle](vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md#a-usercontrol-array-element-holding-a-project-usercontrol-6685).
- **Coordinate-system limits** ([#4693](https://github.com/hexide-io/HexIDE/issues/4693), final measurements in oracle PR #5514):
  saved UserControl User scales without origins or extents now use one twip per unit. Scale members through an Object holding Me
  or the extender raise 438; Set of the bare UserControl base-class name raises its
  measured compile error as the statement runs. ScaleX/ScaleY invalid argument counts raise compile errors
  early-bound and 450 late-bound. Form and PictureBox Line ends follow the current container scale and origin
  ([#5530](https://github.com/hexide-io/HexIDE/issues/5530)).
  A Line saved in a User-scale form or PictureBox loads from the saved origin and extents, using one twip per unit
  on an axis with no saved extent. A saved zero extent and a designer Line's scale with an origin still refuse.
  A Line directly on a UserControl's own designer keeps its existing units, and VB6's behaviour there is unmeasured.
  [#7556 measurements](vb6-fidelity-oracle/the-line-control.md#a-line-saved-in-a-container-with-a-user-scale-2026-12-22-7556-make-native-and-p-code-sp6).
  Other unmeasured Line modes and positions in containers without a runtime scale mapping remain refused
  ([#7556](https://github.com/hexide-io/HexIDE/issues/7556)).

- **Clipboard text is partial (#1156):** Clear, SetText, GetText and GetFormat(vbCFText) use the host clipboard.
  RTF text, the measured `vbCFLink` results and queries over the formats supplied by text and RTF are implemented
  (#4955). Image/data methods still refuse (#4682), as do other format queries and Link reads when the clipboard
  holds formats besides text and RTF (#5075). VB6 preserves other formats on SetText. The Avalonia host
  snapshots readable non-text formats and writes them back with the
  replacement text (#1246). Unreadable formats are refused before writing; Clear removes all formats.
- **`Global`** (`Global x As Integer`) **works** and is correctly *not* a gap — `GLOBAL` is in the grammar's
  `visibility` rule, so it hoists like `Public` (subject to the same cross-module unqualified-variable-read gap in
  *Partial*). Noted only because it is an ancient construct one might expect to be missing.

## Source limits deliberately lifted (#3203)

HexIDE continues to run source beyond VB6's mechanical line limits, by decision in
[#3203](https://github.com/hexide-io/HexIDE/issues/3203). The bundled server warns rather than refusing:
more than 24 continuations (including extra 1,023-character pieces), or a physical line over 1,023 characters.
It never copies VB6's silent tail loss. "Statement too complex" is not predicted: the
[measurements](vb6-fidelity-oracle/long-lines-line-continuations-and-long-expressions.md) give a fitted budget,
not a general rule. The interpreter is unchanged, including #1930's Error 28 guard. The seven deep-chain corpus
rows (2466, 3139, 3665, 4040, 5891, 6045, 6112) pin that guard in `ExpressionDepthGuardTests`, not VB6 behaviour;
VB6 refuses those modules before running them. No language-support inventory counts change.

## VBA7 integers (#1548)

[#4302](https://github.com/hexide-io/HexIDE/issues/4302) implements the Excel x64 rows recorded in that issue
(measuring PR #3965): LongLong/LongPtr declarations, conversions, arithmetic, Variant overflow, literals,
comparison and formatting, plus DefLngLng/DefLngPtr. VB6 keeps the measured unknown-name errors
(measuring PR #4247), at execution where necessary, and user-defined names still win.

[#4399](https://github.com/hexide-io/HexIDE/issues/4399) adds the measured Excel x86 target (oracle PR #4398):
LongPtr and DefLngPtr use Long, CLngPtr uses CLng, and the six built-in compilation constants select
the measured branches. LongLong/CLngLng remain unknown, ^ remains exponentiation, and PtrSafe is optional.
DefLngLng retains the VB6 diagnostic as reasoned: its Excel x86 text was not read. LongPtr UDT layouts,
array bounds and For counters at 32 bits remain unmeasured; this change adds no layout or counter rules.

Still unmeasured and explicitly refused under #1548: LongLong array bounds and For counters;
Len/LenB/Get/Put of a UDT containing LongLong; and conversions to LongLong from source types other than
Integer, Long, Byte, LongLong, Single, Double and measured decimal/hexadecimal strings. Named arguments
and unmeasured argument counts for the conversions also refuse under #1548. These are missing
measurements, not a language-analysis boundary. Intrinsic arguments containing LongLong are limited to the
measured first-argument calls listed in MISSING_LANGUAGE; other intrinsics/positions, LenB of a Variant,
and other conversions still refuse under #1548. The review measurements in [#4302](https://github.com/hexide-io/HexIDE/issues/4302)
(oracle PR #4383) add Decimal division, Date multiplication, rounded integer/bitwise partners,
Or/Xor/Eqv/Imp/Not, minimum-value overflow errors, and Abs/Int/Fix/Sgn. Comparisons use exact integer
or Decimal domains, or Double for Single/Double/String/Date; Currency comparisons and LongLong
Select Case selectors remain refused. Out-of-range integer/bitwise operand coercions, bitwise Date/Empty partners, and out-of-range or unmeasured `^`
literal forms and a `^` read on a name declared as another type remain refused under #1548.
Adjacent `^` is a type character in 64-bit projects and an operator in VB6; after `)` it stays an
operator (reasoned, unmeasured). The bundled LSP grammar gained syntax support for `DefLngLng`, `DefLngPtr`
and the `^` suffix on integer literals and declarations in #4365.

## Slot lifetime (#79)

## Slot lifetime (#79, #4375)

Procedure activations reclaim their allocated slots after scope-exit reference releases, including on error
unwind and failed parameter binding. Static slots pass to the run or instance and remain persistent; ByRef
aliases never belong to the callee. Freed slot numbers are not reused, and exhausted numbering raises error 7.
Debugger inspection treats freed slots as out of scope.

Instance fields and instance Statics still retain their storage after termination ([#4375](https://github.com/hexide-io/HexIDE/issues/4375)). Freeing them
waits until member accesses on terminated instances have been counted, as #79's design note requires: one is a
holder HexIDE missed, and freeing would turn it into a crash. #4375's in-tree count, on 2026-11-17, found none across
the Runtime and Runtime integration suites, Battleship and the IDE suite with its 36-project corpus. The #2067 sweep
of third-party projects is still uncounted: it runs strangers' code, so it needs a container or a throwaway VM.
The per-call copy of the module environment that #79 also found was removed by #2120.

## App logging (#2552)

File logging implements the [native and p-code measurements](https://github.com/hexide-io/HexIDE/issues/2552).
Default and explicit NT logging deliberately write no event, on every platform, while exposing the measured
mode/path. The supervisor's 2026-10-28 decision avoids registering a system-wide Windows event source with
administrator rights on the developer's machine; no such facility exists off Windows.

Unmeasured logging modes, omitted mode, conversions beyond String paths and Integer/Long mode/type/message
arguments, event types other than 1/2/4/9, nonempty NT paths, non-ASCII file bytes and file-failure error
semantics are explicitly refused with HexIDE's not-implemented error. LogPath after off/18 is unmeasured
and stays unchanged. Relative paths follow the existing file policy (project folder, then ChDir), so an
unsaved relative path is refused rather than written into the IDE's own working directory.

## Known host limitation

- **Array allocation ([#7047](https://github.com/hexide-io/HexIDE/issues/7047)):** before allocating an array,
  HexIDE raises 7 when its estimate is over half of the memory the GC reports available.
  The estimate starts at 81 bytes an element and samples one element to account for a fixed-length String's
  width or a Type's fields, including array fields.
  `ReDim`, `ReDim Preserve` and `Get` all pass through this check. VB6 needs far less per element, so on a small
  machine this refuses arrays vb6.exe could hold. A `ReDim b(1 To 100000000) As Byte` estimates 8.1 GB, and is
  refused where the GC reports under 16.2 GB. The cost is every element boxed up front, which
  [#7002](https://github.com/hexide-io/HexIDE/issues/7002) tracks. Estimates under 64 MB aren't checked. Each array
  a Type holds is checked on its own as the Type is built. So a Type whose array fields each fit the budget, but
  together don't, is still built: once when it's sampled, as it is for one variable of that Type (reasoned from the
  allocation path, not run).

- **Sorted ListBox/ComboBox order (#5059):** off Windows, sorted lists use the host's case-insensitive
  comparison in the program's culture, as decided on the Team Desk (2026-11-20). Hyphens, apostrophes
  and some symbols can therefore sort differently from VB6's Windows order. Windows uses its own
  comparison in the program locale. The [measured en-GB rows](vb6-fidelity-oracle/the-order-a-sorted-listbox-or-combobox-keeps.md)
  cover plain/checkbox ListBoxes and ComboBox Styles 0/2; applying the same rules to Style 1 and other
  locales is reasoned. Mapping Windows locale orders across hosts is [#5105](https://github.com/hexide-io/HexIDE/issues/5105).

- **Linux locale categories (#798):** the program uses one culture, captured from .NET's
  `CultureInfo.CurrentCulture` as `VbLocale.Default`. Separate `LC_TIME` and `LC_NUMERIC` overrides
  are not applied, so date and number parsing and formatting can differ from the desktop's split locale.
  The decision on 2026-10-26 was to document this limitation and leave runtime behaviour unchanged.

---
# HexIDE VB6 Interpreter — Categorised Gap Report

The audit verified 55 interpreter gaps, every one a real divergence from VB6/VBA, and **43** are still open. **Missed** *(originally 15 — now **0**, cleared
in the 2026-08-10 doc-debt sweep)* were silent, undocumented omissions — statements/operators/intrinsics that threw
`NotImplementedException` (or misrouted) with no wall/deferral note. The spec's "every wall is documented" rule now
holds. **Deferred** are acknowledged backlog items on the post-launch fidelity roadmap — intended eventually, not
walled. **Walled off** are principled, by-design permanent boundaries (the RDC/TB line) — each one *relates two
symbols without executing them*, which is binding, which is the AST. **Platform limits** are real and hard but
are NOT that boundary — COM/OLE is in scope and Windows-gated, per CLAUDE.md. **Partial** work for a real subset but fail on specific
paths. **Other** is what fits none of these.

Counts of open entries — Missed: **0** (was 15; cleared 2026-08-10) · Deferred: 15 **+ 6 reclassified** · Walled: **5** (was 13) ·
Platform: 5 · Partial: 11 · Other: 1. An entry fixed since the audit is not counted: it moves to
[*Fixed since the audit*](#fixed-since-the-audit) at the end of this file.

> **The Walled count fell from 13 to 5 on 2026-09-02**, not because anything was implemented but because the
> section was audited entry by entry against the code and the documents it cited. Nine entries were
> deferrals or platform limits wearing a wall's label, and roughly nineteen of its thirty citations pointed
> past end-of-file or at sections that exist in no file. See the note at the head of that section.

## Missed — CLEARED (2026-08-10 doc-debt sweep)

> **All 15 formerly-undocumented throws are resolved** — 5 implemented, 9 reclassified as Deferred, 2 as Walled — so
> none is an *undocumented* throw and the spec's "every wall is documented" rule holds. Disposition (the original
> per-item findings are retained below for detail):
> - **Implemented:** **Erase** (dynamic → free / then `UBound`·index → Err 9; fixed scalar → bounds kept, elements
>   reset; oracle-pinned) · **Mid statement** `Mid(s,i[,n])=repl` (in-place, length never grows, `start` out of range
>   → Err 5; oracle-pinned; #2623 adds `Mid$`, UTF-16 byte writes through `MidB`/`MidB$`, and Err 94 for a Null
>   target or replacement) · **DoEvents** (no-op → Integer 0; since #766 it runs what is waiting, and still returns 0) · **Beep** (really implemented as of
>   2026-09-02 — `Console.Beep()`, platform-guarded and fail-safe; the earlier cross-platform justification for
>   the no-op was measured and found wrong) · **Option Compare / Option Private
>   Module** (now tolerated — the module loads; `Option Compare Text` is recorded per module and honoured by `Like`
>   (#1547), the comparison operators and Select Case (#1567), and by a string function given no compare (#1572)) · **Deftype** (#169: a letter table the pre-pass collects, consulted wherever a declaration has no As
>   clause; oracle-pinned) · **Conditional compilation** (#1112: `#If` and `#Const` applied to the module's text before the
>   parse, so an inactive branch is never parsed; oracle-pinned).
> - **→ Deferred:** Load/Unload (since built, for control-array elements and for whole forms, #822/#973) · chained
>   index groups (`Split(s)(0)`; since fixed, #1476) · AddressOf · **Declare … Lib** (no longer
>   fails the module load — a compatible declaration is collected, so the module runs;
>   [#4245](https://github.com/hexide-io/HexIDE/issues/4245) rejects `PtrSafe` for VB6 and requires it for
>   64-bit VBA7, using the issue's measured rows; [#4820](https://github.com/hexide-io/HexIDE/issues/4820)
>   makes off-Windows calls raise trappable 53 with the original Lib string after evaluating arguments,
>   except `.dylib`/`.so` names (including versioned `.so`), which take the Windows refusal path.
>   [#7132](https://github.com/hexide-io/HexIDE/issues/7132) makes that path stop with an untrappable refusal
>   naming the procedure, Lib string and any Alias after evaluating arguments. In the missing-library case,
>   a call through an Alias raises the same 53 (measured), and a named
>   argument is placed by the Declare's parameter name and evaluated once before error 53
>   (measured in [#4869](https://github.com/hexide-io/HexIDE/issues/4869));
>   no native library is loaded) · selection/system/financial intrinsics (IIf, Choose and Switch
>   have since been added, and every financial now runs: DDB, IRR and MIRR with the closest evaluation models).
> - **→ Platform limits:** AppActivate / SendKeys (OS automation). The array-element/call-result lead in a member
>   chain, once walled here, has since been fixed: see its entry below.

_Original per-item findings (retained for detail; dispositions above supersede the "Undocumented" notes):_

- **Beep / AppActivate / SendKeys** — all three visitors throw `NotImplementedException` (StatementExecutor.cs:101-114, 911-914); real VB6 statements (system tone / activate another app / send keystrokes). Undocumented.
- **Load / Unload** — a form's `Load`, and `Unload` of any form, are implemented (#973, #822): a run is one program of every form, a form's name makes its default instance on first use, and a use of its control or built-in member loads it, as VB6 does. `Load` and `Unload` of a control-array element are as before. `Show vbModal` and a `Sub Main` that shows forms followed in slice 2a.2. `Forms`, the loaded forms in load order, followed in #2496. Explicit `New Form2` now creates a separate instance with its own window context, without changing the default name ([#4598](https://github.com/hexide-io/HexIDE/issues/4598), measured VB6 SP6, native and p-code). `As New Form2` uses that path at first use, preserves identity across Unload and recreates after Set to Nothing ([#4640](https://github.com/hexide-io/HexIDE/issues/4640), measured VB6 SP6, native and p-code). `Load` also accepts an element of a module-level form array declared `As New` ([#6403](https://github.com/hexide-io/HexIDE/issues/6403), measured on VB6 6.00.9782).
- **DoEvents** — wholly absent from the interpreter (0 hits); VB6 intrinsic that yields to the message queue and returns the open-form count. Undocumented.
- **Erase** — `VisitEraseStmt` throws (StatementExecutor.cs:253-255); VB6 reinitialises fixed arrays / frees dynamic-array storage. Undocumented.
- **Mid statement** (`Mid(s,i,n) = ...`) — `VisitMidStmt` throws (StatementExecutor.cs:675); VB6 replaces chars in place without lengthening. Every doc reference is to the Mid *function*. Undocumented.
- ~~**Deftype** (DefInt/DefLng/DefStr A-Z…) — grammar parses it but StatementExecutor.cs:164-167 throws and PrePass has no handler; VB6 declaration-section default-typing by first letter (runtime, so not CST-walled). Undocumented.~~
  — **FIXED 2026-10-23 (#169)**: the pre-pass collects a letter table, which is collection, not binding, and every
  declaration with no As clause reads it. Oracle-pinned; see the oracle's "DefType".
- ~~**Conditional compilation** (`#If/#ElseIf/#Else/#End If`, `#Const`)~~ — **FIXED 2026-10-23** ([#1112](https://github.com/hexide-io/HexIDE/issues/1112)): each module's directives are applied to its text before the parse, so an inactive branch is never parsed, and every directive is evaluated as vb6.exe measured; see the oracle's "Conditional compilation". This is collection, not binding: it reads constants and never relates one symbol to another.
- ~~**Array-element / call-result lead in a member chain** (`arr(i).Name`, `GetObj(x).Foo`) — ExpressionExecutor.cs:406-411 accepts only a bare-variable lead, so a call/array lead silently misroutes into the leading-dot `With` branch (wrong object / Error 91); write path throws (StatementExecutor.cs:527-529). Valid core VB6. Undocumented (only the UDT-array sub-case is walled).~~
  — **FIXED**: an indexed or call lead is evaluated first (`ExpressionExecutor.cs`, `Command1(i).Caption`), and
  `a(0).Name = "A"` reads and writes (`ArrayLetCopiesTests`).
- ~~**Chained index groups** (`Split(s)(0)`, `Array(1,2)(1)`, `f(1)(2)`)~~ — **FIXED 2026-10-23** ([#1476](https://github.com/hexide-io/HexIDE/issues/1476)): a call's result, an array's element and a member's result index and write as vb6.exe measured, in its order of evaluation; see the oracle's "Indexing a call's result".
- **AddressOf** — parses but throws (ExpressionExecutor.cs:816); VB6 passes a procedure address as a Declare-API callback. Undocumented (natural home is a Declare/Win32 wall).
- ~~**String relational comparison** (`"a" < "b"`, `<=`, `>`, `>=`)~~ — **FIXED 2026-08-03**: the operators now
  route two-string operands through the ordinal (`Option Compare Binary`) `TryCompareTo`, oracle-pinned.
  (Audit nit corrected: the cause was that `TryUnpack<TT>` has *no `string` branch*, not a numeric coincidence.)
  **String/number comparisons fixed (#211):** [measured typed/Variant rules](vb6-fidelity-oracle/a-string-compared-with-a-number.md)
  now run, including Decimal as a Variant number and Variant Strings against typed Currency, Boolean
  or Date ([#211, 2026-11-18 measurements](https://github.com/hexide-io/HexIDE/issues/211), oracle PR #4687). Default-member reads retain typed/Variant origin for these comparisons (#174; [measurements](vb6-fidelity-oracle/an-object-used-as-a-value.md#a-default-members-value-compared-with-a-string-2026-11-14-174s-review)).
- **Declare Sub/Function … Lib** — declarations load; off Windows, missing Windows-library calls raise trappable 53 after evaluating arguments ([#4820](https://github.com/hexide-io/HexIDE/issues/4820), measured there). Windows and `.dylib`/`.so` calls evaluate arguments before an untrappable refusal naming the procedure, Lib string, any Alias and [#6383](https://github.com/hexide-io/HexIDE/issues/6383) ([#7132](https://github.com/hexide-io/HexIDE/issues/7132)). In the missing-library case, an Alias call raises the same 53 (measured) and a named argument is placed by the Declare’s parameter name and evaluated once before error 53 (measured in [#4869](https://github.com/hexide-io/HexIDE/issues/4869)). An expression calling a parameterless Declare Function can omit parentheses and reaches the same outcome. [#6601](https://github.com/hexide-io/HexIDE/issues/6601)
- **Unqualified calls from unread references** — if no procedure resolves, a project that references an unread library stops with an untrappable refusal naming the procedure and [#7120](https://github.com/hexide-io/HexIDE/issues/7120). This covers the DAO `OpenDatabase` calls identified in [#7132](https://github.com/hexide-io/HexIDE/issues/7132).
- ~~**Option Compare [Binary|Text] / Option Private Module** — PrePass.cs:46-50 throws for both (module fails to load).~~ Both load. **`Option Compare Text` is done (#1567)** for the comparison operators, `Select Case` and, with a compare of 1, InStr, InStrRev, Replace, Split, Filter and a Collection's keys, all through `VbTextCompare`, whose rows are vb6.exe's measured order. A string function given no compare takes the module's mode too (#1572). Two things remain:
  - **Other locales are a wrong-value risk, not just a gap.** The rows were measured under en-GB and are applied in every locale. Where Windows tailors the sort, such as Swedish å, ä and ö, or Turkish i, HexIDE would give en-GB's answer and nothing would say so (#1573).
  - **Other Unicode order remains unmeasured here.** Comparison now folds the measured full-width digits and letters and kana forms, with two-level kana weights and prolonged/iteration marks last (#5253; [oracle PR #5252](vb6-fidelity-oracle/text-compare-beyond-latin-1-width-kana-and-the-double-byte-locales.md)). Other characters keep the invariant-lowercase fallback after the Latin-1 rows; width/kana search is unchanged and unmeasured.
  `Like` keeps its own per-character fold (#1547), which nothing has measured against the compare. A different comparer was weighed and refused: .NET's ICU collation, and Windows' NLS mode, which is process-wide. Measured on the same pairs, ICU got 6,337 of the 212,956 wrong, against the rows' 0.
- **Static local variables / Static procedure modifier** — **done (#1491).** A Static's slot is kept per declaration, for the run in a standard module and per instance in a class or form, and a `Static` procedure makes its Dim locals Static (oracle, "Static"). Collected at procedure entry like any local; nothing relates one declaration to another.
- **Selection/system/financial intrinsics** — DDB (#2524, issuecomment-6954532512), IRR and MIRR (#2525) run with the closest evaluation models found, by Jen's 2026-11-17 decision. Their documented numerical differences remain. The measured arguments, p-code domains, long schedules, zero and negative DDB bases through period 2, negative MIRR radicands and rate -1 interest/principal cases now run. Non-finite arguments, the zero IRR guess and the 1E+308 interest/principal precision domain remain refused ([#4883](https://github.com/hexide-io/HexIDE/issues/4883)). NPV now matches all five measured rows; measured conversions, arrays and arithmetic errors run (#4883), with non-finite arguments still refused. The [precision note](financial-precision-2525.md) records the models and nearest misses. The rest of this group now runs, measured: IIf and Choose (#1461, #1464), Command (#742), RGB and QBColor (#826), Switch, Environ and Error() (#1560), Partition (#2526), and SLN and SYD (#2524).
  - **DDB runs, with one measured rounding divergence** (#2524). Jen approved the closest model (issuecomment-6954532512): `scripts/probes/depreciation-2524.py` mask 2 rounds only the base to Double. Nine of ten [measured rows](vb6-fidelity-oracle/ddb-sln-and-syd.md) match exactly, including all error-5 rows; period 10 computes `40361F5F40D83791` versus measured `40361F5F40D83797`, six ULPs below, but both print `22.1225472000002`. Measured argument counts and conversions now run (#4883); measured non-positive bases through period 2 and long lives run, and such a base past period 2 is refused ([#4883](https://github.com/hexide-io/HexIDE/issues/4883)). Non-finite inputs still refuse. Named arguments run by DDB's measured names (oracle PR #4469). A model matching every row can replace this one. SLN's and SYD's exact intermediates do not establish VB6's algorithm. Measurements belong to hexide-int.

## Deferred

- **File statements** — each one runs now, and what stays deferred is the unmeasured subsets named here. Lock and Unlock run within the program since [#2553](https://github.com/hexide-io/HexIDE/issues/2553): whole-file and inclusive ranges, including an omitted start; other handles’ Get/Put and sequential Line Input respect them. Cross-process locking and Binary text reads under range locks remain unmeasured; range conversions other than Byte/Integer/Long are refused as not implemented. Reset closes all files and flushes buffered writes (#2521). Width # runs for the measured sequential-file cases ([#2554](https://github.com/hexide-io/HexIDE/issues/2554)); Binary/Input accept it, with their effect unmeasured, and Random remains refused. Random and Binary files, Get, Put and `Len =` run since [#1646](https://github.com/hexide-io/HexIDE/issues/1646), including fixed-length Strings, fixed-string Type fields and fixed-string arrays (#179), and the measured packed layouts of Type arrays and array fields ([#4925](https://github.com/hexide-io/HexIDE/issues/4925)). Sequential files run: Open, Close, Print #, Line Input #, FreeFile and EOF (#1145), Input # and Write # (#1521), and LOF, Loc, Seek and the Input function ([#1645](https://github.com/hexide-io/HexIDE/issues/1645)).
- **File/directory management** (Kill, Name…As, FileCopy, MkDir, RmDir, SetAttr) — implemented from compiled EXE measurements (#1561). Host attributes and long-name matching diverge as recorded in the fidelity oracle.
- **Two programs that append to one file at once keep every line** ([#8762](https://github.com/hexide-io/HexIDE/pull/8762)): on purpose, not as VB6. Each of its programs goes on from where the file ended at its `Open`, so the last to close writes over the other's lines ([measured](https://github.com/hexide-io/HexIDE/pull/8724)). Here what's printed goes to the end of the file as it is when it's written out, whole lines at a time. After a `Seek` statement to anywhere but the end it goes where the program said. That's tested with two programs on one computer. Two computers with one file on a server haven't been tried ([#8859](https://github.com/hexide-io/HexIDE/issues/8859)).
- **Remaining file-related functions** — FileAttr runs for all five modes, including Input 1; ReturnType converts as CInt, defaults to 1, and other values raise 5 ([#4145](https://github.com/hexide-io/HexIDE/issues/4145)). InputB/InputB$ now read raw bytes from Binary and Input files, including odd counts, with the measured errors and positions ([#4895](https://github.com/hexide-io/HexIDE/issues/4895), [oracle PR #4896](https://github.com/hexide-io/HexIDE/pull/4896)). Append raises 54, or 5 for a negative count; Binary files changed while open are read as they are now ([#4927](https://github.com/hexide-io/HexIDE/issues/4927), [oracle PR #4942](https://github.com/hexide-io/HexIDE/pull/4942)). Input files changed while open share a 512-byte buffer across InputB, Input, Line Input and Input #; Binary text reads see current bytes ([#4944](https://github.com/hexide-io/HexIDE/issues/4944)); Binary reads past the current end are refused by design, because VB6 returns stale buffer bytes there and HexIDE doesn't invent them (#4927); LOF, Loc, Seek and Input/Input$ run ([#1645](https://github.com/hexide-io/HexIDE/issues/1645)). FreeFile/EOF and the sequential statements run (#1145); FileLen, Dir/Dir$, CurDir, GetAttr and FileDateTime now run (#1561). Their named arguments are accepted with the measured names (#4145).
- **GoSub/Return, On expr GoTo/GoSub** — run for top-level labels through nested passes of the procedure driver ([#4726](https://github.com/hexide-io/HexIDE/issues/4726), measured rows G1–G35, G41–G42; oracle PR #4727). Integer-overflow selectors raise 6, and Resume in a routine reached from an active handler resumes the handler's error, as measured in oracle PR #4986 ([#4880](https://github.com/hexide-io/HexIDE/issues/4880)). `GoTo` and `Resume` reach a label inside a block that is running (#8047); a `GoSub` routine there, and an `On Error GoTo` handler there, are still refused. A nested `Resume` re-enters its block since #5972.
- **Date / Time statements** — plain and `$` assignments reproduce the conversion errors (13 and 91) and unprivileged error 70 measured in [#4681](https://github.com/hexide-io/HexIDE/issues/4681), SP6 native and p-code. HexIDE deliberately never changes the host clock and raises 70 even elevated, where VB6 sets it. This is the maintainer's decision (2026-11-24, recorded on #4681). Today a program moving the machine's clock reaches TLS, Kerberos, scheduled tasks and file timestamps, and gives elevated untrusted code a way around expiry checks. There is no opt-in unless someone brings a serious use case. VB6 itself raises 70 unelevated, which is how an IDE normally runs, and a program compiled with vb6.exe still sets the clock as VB6 does. The additional scalar types and boundary Strings measured in [#4733](https://github.com/hexide-io/HexIDE/issues/4733) (measurement PR #4777) now follow their measured 13/70 results; a class default member returning Date is read, including through As Object. [#7557](https://github.com/hexide-io/HexIDE/issues/7557) (measurement PR #7682) adds error 438 for a class with no default member and error 13 for a default result other than Date or String, including a returned object. A TextBox's Text is read early-bound and through As Object. The follow-up measurements in #7557 (PR [#7716](https://github.com/hexide-io/HexIDE/pull/7716)) add conversion by the complete characters of odd-byte Strings, also through a default, and by the String or Date default of the measured late-bound controls. The measured nonconvertible controls, Missing, unsigned Automation Long (VT_UI4) and LongLong (VT_I8) raise 13. The other measured Automation tags (VT_I1, VT_UI2, VT_UI8, VT_INT and VT_UINT) have no distinct runtime representation. A Form or Collection raises 450. [#7696](https://github.com/hexide-io/HexIDE/issues/7696) and its [oracle rows](vb6-fidelity-oracle/the-date-and-time-statements.md) cover whole Types and more defaults. The whole-Type coercion error is raised as the statement runs and cannot be trapped by On Error. A control default is read once, so an unavailable read such as the Path of a DirListBox without a current folder keeps its own refusal. A class default needing an argument raises 449 without running, and a default Sub that completes raises 13 at the clock statement. Proxy objects and other operands without a measured conversion rule still refuse.
- **Project resource functions (#2626)** — LoadResString and LoadResData read the project's snapshot; LoadResPicture loads measured 24-bit bitmaps and icon/cursor groups. Named arguments and program-locale selection run, including a sole other-language block and no fallback for empty string slots. Ambiguous unmatched languages, animated cursors, other image layouts and other argument conversions remain explicitly refused. Picture Type is Integer and Width/Height are Long HiMetric, including LoadPicture; native Handle and default Long handle conversion remain unimplemented. Group image selection (32×32 if present, otherwise largest scaled) is rendering policy, not a measured VB6 choice. Provenance: [original resource measurements](vb6-fidelity-oracle/loadresstring-loadresdata-and-loadrespicture.md) and [#2626's 2026-11-14 measurement comment](https://github.com/hexide-io/HexIDE/issues/2626).
- **Metafile pictures ([#6526](https://github.com/hexide-io/HexIDE/issues/6526))** — LoadPicture reads placeable WMF sizes through whole twips (Type 2) and EMF sizes from the signed frame (Type 4). The measured EMF layout saves byte for byte. DragIcon, Icon and MouseIcon raise 380 and keep the prior icon. Assigning to a display Picture refuses before replacing it because the drawing measurements yielded no rule. One-zero-dimension WMFs, other EMF header layouts, WMF saving and saved metafile picture records remain unimplemented. [SP6 native and p-code measurements](https://github.com/hexide-io/HexIDE/pull/6643).
- **SavePicture statement** — **Partial (#992):** writes measured BMP layouts (8/24/32-bit, 40-byte DIB header, bottom-up, uncompressed, full 256-entry tables for 8-bit), JPEG as 24-bit BMP using decoded pixels, the measured GIF shape (one full-canvas image at 0,0, full global table, only one preceding Graphic Control Extension, no local table/interlacing, unused transparent index) as indexed BMP, and single-image 32×32 icons. Empty pictures raise 380 and missing folders raise 76. Existing plain files are rewritten in place, preserving creation time; read-only files and Windows hidden files raise 75 with the original path and remain unchanged ([SP6 overwrite measurements, #992](https://github.com/hexide-io/HexIDE/issues/992), 2026-11-23). Named Picture/FileName work in either order. [SP6 fixtures and scope](https://github.com/hexide-io/HexIDE/issues/992#issuecomment-7094565387); [error measurements](vb6-fidelity-oracle/loadpicture-file-kinds-and-file-errors.md). Other layouts, Image (#991), conversions and other write errors remain explicit refusals; JPEG decoder colours can differ from VB6.
- **Cursor pictures (#6525)** — `LoadPicture` converts uncompressed 1-, 4-, 8-, 24- and 32-bit cursor images to monochrome and keeps the AND mask. Indexed images use the first palette entry with the smallest squared RGB distance to white. The distance formula is reasoned beyond the measured exact and near whites and red/yellow comparisons. At 24 bits only RGB white draws white, and at 32 bits its fourth byte must be zero. Inverting pixels load and retain both the AND and XOR bits, so a Picture variable, MouseIcon, saved MouseIcon read and SavePicture can use the picture. Assigning it where it would draw refuses before replacing the previous picture. For ordinary icons the decoder shows the background at those pixels, where VB6 inverts it. [#6662](https://github.com/hexide-io/HexIDE/issues/6662) tracks drawing inverting pixels for either file kind. A 1-bit cursor cut short in its XOR bitmap or AND mask raises 50003, “Unexpected error”. `SavePicture` writes a 32×32 cursor as a 4-bit icon with Windows' 16-colour palette and zero directory planes and bit count. A 4-bit 32×32 icon uses the same palette and directory fields, keeping the exact colours of its pixels. A used colour outside the palette refuses. Other cursor save sizes, PNG cursor images, hotspots, drawing outside the measured PictureBox setup and cursor records beyond a form's saved MouseIcon are unmeasured. [VB6 SP6 measurements, PR #6642](https://github.com/hexide-io/HexIDE/pull/6642).
- **Type-hint suffixes & $-typed string twins** (`Left$`, `Mid$`, `Format$`, `x%`, `s$`) — tracked by [#742](https://github.com/hexide-io/HexIDE/issues/742). A read through a character is the variable of the bare name, checked against its type, for all six, since #742 (measured, oracle "A name read with a type character"), and a declaration with one, `Dim n$`, takes its type since #2409. **#739 fixed:** a suffixed assignment now reaches the bare variable, checks its declared type and implicitly creates a typed variable on first use. The oracle's 2026-10-11 assignment probes measure all six characters, module and local, with and without Option Explicit. A `For` counter through any of `% & ! # @` is the variable of the bare name at every scope, and `Next i%` runs, measured on 2026-10-27 ("A For counter written with a type character"); an undeclared `$` counter is refused, unmeasured. A module-qualified read checks the character too. A `Function` declared with one (`Function GetName$()`) parses, and returns the type the character declares; a call may carry the character, checked against that type, and the body may assign the return through it, `GetName$ = …` ([#740](https://github.com/hexide-io/HexIDE/issues/740), measured for all six). VB6 core syntax, $-intrinsics return String not Variant. A call written with a `$` now runs (#1071): `Trim$(s)` and the other 22 library `$` forms answer as their plain form with a String, a Null raising 94, and a user `Function Trim` declared `As String` answers `Trim$` (oracle, "The library's `$` forms"). A `$` the oracle has not measured on that name stops the run naming #742. What is deferred is a `$` call the oracle has not measured, `Date$` and `Time$` read bare, and a character on a form's member (#742); #739 fixed assignment targets and #740 the Function declaration, and neither waited on it. An array's element has been stored into through its character, `a$(1) = "x"`, since #8817, and a property through its own. A character on a Type's field isn't checked: `r.s% = 7` stores into a String field, where VB6 doesn't compile it (measured). `MISSING_FEATURES.md`'s "VB6 built-in functions" row records what remains.
- **Named arguments** (`:=`) — **Done for procedures, methods and intrinsics (#1465):** a named argument binds to the parameter of its name, in a call to the program's own Sub, Function or class method and to the 118 intrinsics with measured parameter names (#4145 measured the remaining names; ChrB runs its measured conversions (#4576); IRR and MIRR run with documented precision differences (#2525)), and named arguments are evaluated in parameter order, not the order written (measured; oracle, "Named arguments"). VB6's compile errors ("Named argument not found", "Named argument already specified", and the rest) are raised as the statement runs. **Measured control/form subset ([#1474](https://github.com/hexide-io/HexIDE/issues/1474), 2026-11-18 comment; measuring PR #4717):** ListBox/ComboBox AddItem(Item, Index) and RemoveItem(Index), TextBox/form Move(Left, Top, Width, Height), ZOrder(Position), form TextWidth(Str) and PictureBox ScaleX(Width, FromScale, ToScale) bind names through the same parameter-order binder. TextBox/form Move and PictureBox ScaleX optional gaps raise 448 before dispatch, even positionally. Through Object/Variant, any control/form name raises 448; `As Control` (also `As VB.Control`) refuses names too ([#4737](https://github.com/hexide-io/HexIDE/issues/4737), SP6 native/p-code, measuring PR #4753). Late-bound Collection names still work, including statement-form Before. TextWidth and form ZOrder execution still refuse as not implemented. **[#7584](https://github.com/hexide-io/HexIDE/issues/7584)** adds early-bound names for the measured intrinsic controls and forms and for Clipboard SetText, GetText, GetFormat and SetData. Move and ScaleX/ScaleY reject optional gaps on the added targets. Show, PopupMenu and PaintPicture pass gaps as omitted. The new binding preserves execution refusals, including PopupMenu, PaintPicture, Drag, text metrics and Clipboard SetData. See the [SP6 native and p-code measurements](vb6-fidelity-oracle/named-arguments.md#named-arguments-to-the-other-control-and-form-methods-2026-12-22-7584-sp6). Remaining names without measured parameter sources refuse under [#7723](https://github.com/hexide-io/HexIDE/issues/7723).
- **Const semantics** (type hints, read-only enforcement, cross-module ordering, a procedure's Consts) — measured (#873): within a module, and within a procedure, a Const may read only what is declared above it, at every scope probed; across modules the order is free, but the modules' Consts must not form a cycle ("Circular dependencies between modules", checked per module). VB6 also accepts type characters and rejects reassignment. **Done in #873:** a module-level Const is checked against those rules as it runs, and a Const's `As` type converts its value as a store does, at both levels. **Done in #893:** another module's Const read initialises that module's declarations on demand, with the measured per-module cycle error; the startup module completes its declarations before harness statements create a class that reads them. **Done in #894:** forward-local-Const reads are checked at procedure entry; other procedure constant-expression checks remain unchanged. Reassignment is refused (#1003). Type characters are done in [#1614](https://github.com/hexide-io/HexIDE/issues/1614): one is the As clause it stands for, measured.
- **Missing string/format intrinsics** — StrConv, StrComp, LenB, AscB, MidB, LeftB, RightB and InStrB are registered and run (`VB6BuiltIns.Strings.cs`). ChrB and odd MidB/LeftB/RightB results run with the measured uses in [#4576](https://github.com/hexide-io/HexIDE/issues/4576); InputB/InputB$ now supply raw file bytes with the measured restrictions ([#4895](https://github.com/hexide-io/HexIDE/issues/4895), [oracle PR #4896](https://github.com/hexide-io/HexIDE/pull/4896)). StrConv to and from bytes, a Byte array as a String, and such a String as an argument run since [#8828](https://github.com/hexide-io/HexIDE/issues/8828). Other odd-String uses remain refused ([#1510](https://github.com/hexide-io/HexIDE/issues/1510)). AscW and ChrW landed with #1134. FormatDateTime landed with #2516. FormatNumber, FormatCurrency and FormatPercent landed with #2515; named calls are accepted (#4145); unmeasured positional argument counts, decimal widths and tri-state values remain explicitly refused (the precise limits are in MISSING_LANGUAGE.md).
- **Collection object, For Each over non-array enumerables, CreateObject/GetObject** — **Class enumeration is done ([#4679](https://github.com/hexide-io/HexIDE/issues/4679)):** a -4 Function or Property Get returns a Collection enumerator; the walk visits appended items. The hidden Collection member exposes the measured opaque IUnknown behaviour, following p-code for Let (13). A form passed as Object enumerates its Controls collection ([#6404's VB6 SP6 measurement](https://github.com/hexide-io/HexIDE/issues/6404)). A single built-in control, Screen, App or StdFont raises trappable 438 ([#7006](https://github.com/hexide-io/HexIDE/issues/7006)). UserControls and unsupported proxies are still refused. **Collection and For Each over a Collection are done ([#1471](https://github.com/hexide-io/HexIDE/issues/1471)),** measured on vb6.exe as native and p-code (oracle, "Collection"). `Dim c As New Collection` works since [#435](https://github.com/hexide-io/HexIDE/issues/435). An array `As Collection` runs since [#1482](https://github.com/hexide-io/HexIDE/issues/1482), and keys compare as `vbTextCompare` compares since [#1479](https://github.com/hexide-io/HexIDE/issues/1479), through `VbTextCompare`'s measured rows (#1567). See Platform limits for COM activation.
- **Resume granularity (fault nested in a construct)** — **Runs since [#5972](https://github.com/hexide-io/HexIDE/issues/5972), without a CFG.** As an error that a `GoTo` handler will take unwinds, each block records the statement it was running, and each construct what re-entering it needs: an `If` or `Select Case` the branch it took, a `For` its limit and step, a `For Each` its enumerator, and a `With` its object, which is kept alive through the handler. The handler's `Resume` re-enters the top-level statement along that path and retries the faulting statement, and `Resume Next` goes on from the statement after it. No condition, selector, loop header or `With` object is evaluated again. That matches vb6.exe's rows for a block `If`, an `Else`, a nested `If`, `Select Case`, a `For` body, a `Do While` body and a `With` block, and for `Resume Next` in a block `If` and a `For` body ([measured](vb6-fidelity-oracle/rows-the-1368-rerun-overturned.md), oracle PR #5976). It also follows #877's one-line `If`, where `Resume` retries the `Err.Raise` itself and so raises again whatever the handler changed. **Earlier, #839:** under `On Error Resume Next`, a fault in a block statement's condition or header resumes into the block, because the trap sits where the condition is evaluated. If a block owner records no way back, resuming raises an internal error naming its rule type ([#6007](https://github.com/hexide-io/HexIDE/issues/6007)). A `GoTo` or `GoSub` to a label inside a block still needs the linearized CFG (see the GoSub entry above).
  - **Raised For Each collection declarations (#969):** the fallback reads project Functions, early-bound class Functions and Property Gets,
    module-qualified Functions and untyped array elements from runtime declarations. #3213 corrects the
    unmeasured #969 extensions: parenthesised collections are syntax errors, typed scalar elements
    are compile refusals when executed, and late-bound members count as Variant. See the
    [measurements](https://github.com/hexide-io/HexIDE/issues/3213) and [oracle tables](https://github.com/hexide-io/HexIDE/pull/3215).
    Still refused under Resume Next ([#7558](https://github.com/hexide-io/HexIDE/issues/7558)): multi-hop member chains; leading-dot With members; call/index receivers;
    external receivers without runtime declarations; library/project-qualified calls; indexed member results and bang
    members; and intrinsic references without a declaration in this lookup. Arithmetic collections
    are now syntax errors.
    These are declaration lookups still missing from this fallback, not a binding limit. It does not re-run receivers
    or getters to recover a declaration. The old public array-field fixtures were removed: VB6 refuses
    those class declarations, so they never established runtime fidelity (#3213).
- **GoSub depth before Error 28 (#4726)** — HexIDE raises 28 when 2,000 GoSubs are pending (`StatementExecutor.MaxGoSubDepth`), or sooner if the stack probe fails. VB6 p-code reached **252,154** (G41 and G42, oracle PR #4727). Both trap that 28 in the procedure's own handler, and its Resume Next unwinds the pending Returns. **Why a count:** the handler runs where the GoSub stood, so it needs stack left, and under a debugger's time slice the probe can't see async depth, as for procedures below. Measured on Windows x64, Debug, with only the probe: 290 nested passes on a 1 MiB thread and 2,770 on 8 MiB, after which the handler's first statement raised 28 again. With a cap of 1,000 or 2,000 on 8 MiB, and 5,000 or 20,000 on 64 MiB, the handler ran. **Why 2,000:** the interpreter runs on a 64 MiB thread on Windows and Linux, but on macOS on the main thread, which is 8,372,224 bytes (measured on macOS 27.2). So 2,000 is the highest measured cap that leaves the handler room everywhere. **Divergence:** a program nesting more than 2,000 GoSubs gets 28 where VB6 goes on. And G40's handler, whose first statement calls a procedure, runs that call here, where VB6's had no stack left for it. **Unwinding:** each nested pass throws an error on afresh and yields every 32 passes under a debugger, as each procedure does (#3247, #3250). Without that, a 28 crossing 2,000 passes took 7.6 to 11.5 s to reach the caller's handler (Debug), and 149 s across 8,000. With it, 3.1 s, against 1.6 to 1.8 s for 1,999 passes returning normally: the rest is the deep-stack cost #4775 named, which #4919 cuts. **#4775 investigation:** Release measurements under WSL and on Windows identify garbage collection as the dominant cost. Each collection scans the deep stack, and collections grow with the calls made. Runs with no collections, or a raised gen0 budget, remove most of it, and allocation grows linearly with depth. Product code and GC settings are unchanged. On Windows a warm runaway reaches Error 28 in 0.92–1.20 s, and the first one in a process in 2.92 s. Cutting what a call allocates (about 8 KB, and about 16 KB more a level in an Error 28 unwind) is [#4919](https://github.com/hexide-io/HexIDE/issues/4919). See the [reusable probe and report](../scripts/probes/4775/README.md).
- **Call depth before Error 28** — unbounded recursion now raises VB6's trappable Error 28 instead of killing the process (#80, E6 closed); what remains is *how deep* it gets first. HexIDE's frames are far fatter than compiled VB6's — an async state machine plus an ANTLR visitor walk per call — so on a 1 MB Windows thread stack it reaches ~**198** frames for a bare `Call A(n + 1)` sub and only **74** for a bare recursive Function, against vb6.exe's measured **258,825**. Re-measured 2026-09-02: a *real* recursive Function — `Fact(500)`, an `If`/`Else` body doing `n * Fact(n - 1)` — reaches **100**. **The Function figure is the one that matters**, because it is the shape ported code uses, and it is roughly a third of the Sub figure: a Function frame also carries the return slot, `SeedReturnValue`, and the hold-transfer machinery. 198 reads as comfortable; 74 does not, and a naive recursive sum over a 200-element list is fine in VB6 and dies here. Linux main threads get 8 MB and go several times deeper. **Divergence:** real VB6 code recursing more than a hundred deep gets Error 28 where vb6.exe would complete. Not a regression (the process was already dying at that depth) and not the same axis as `ParseDepthGuard`, which bounds *nesting* at parse time. **The lever, if depth ever becomes a priority, is frame WEIGHT** — the async state machine and the per-call visitor walk — not variable allocation: measured, ten `Dim` locals per call cost **zero** depth, because slots are heap and the limit is the C# stack. Oracle rows under *Out of stack space* in `vb6-fidelity-oracle/out-of-stack-space--error-28.md`. **#2622 stack regression:** adding String-buffer identity as a fourth reference grew `Vb6Value` from 32 to 40 bytes on x64. Keeping that identity inside the existing payload restores 32 bytes without changing pointer relations. The standalone Linux x64 Debug probe on an explicit 1 MB thread reached 24 before and 25 after. Running the same body through the test fixture reached 25 before and 26 after, matching main's 26; these are host measurements, not oracle values. The normal finite-recursion floor remains 30. See the [reusable probe and comparison](../scripts/probes/2622-stack/README.md); Windows confirmation remains with the supervisor. **#2953 investigation (2026-11-03):** a fixed `Down(n)` probe on a dedicated 4 MB Linux x64 thread, Debug with .NET 10.0.14, reaches 263 at `4dfa1624` (September 3) and 108 at `85d64b98` (November 3), repeated identically. The largest isolated drop is #1056 (220 → 187); #1543 loses nine more levels (154 → 145). The measured Debug JIT reservation in `VisitLetStmt.MoveNext` grows from 3,344 to 10,624 bytes across the range. These figures do not replace the historical Windows measurements or establish Release depth. See the [bisect report, complete measurements and reusable probe](../scripts/probes/2953/report.md). No runtime fix was made in this investigation; item 3 of #2953 awaits direction. In [#7315](https://github.com/hexide-io/HexIDE/issues/7315), the Linux x64 `Down(n)` probe on a 4 MiB thread dropped from 108 in Debug on 2026-11-03 to 77 on main (`5527730cf`), then reached 116 in Debug and 172 in cold Release once `VisitLetStmt` finished evaluating its right-hand side before the rest of the assignment ran. On Windows x64, Debug, the same probe read 67 before the split and 106 after, so `StackSpaceTests` puts its floor back to 68. **#3228 (2026-11-06):** VB code runs on the UI thread, which now has a **64 MiB** stack on Windows and Linux; macOS keeps its first thread's 8 MiB. There `Down(n)` reaches about **1,490** levels in a Debug build, where Windows' 1.5 MiB held **31**, and 41 cold to about 90 warm in Release (measured with #3210's probe; [#3228](https://github.com/hexide-io/HexIDE/issues/3228) has the tables). **A count as well as the probe (#3250):** under F5 and in a made EXE, the debugger's time slice yields every 15 ms, which releases the native frames, so on 64 MiB the probe never tripped: a runaway recursion ran past 687,000 calls and 4 GB in a made EXE. One interpreter's VB code now also raises Error 28 at **5,000** procedure activations (`BasicInterpreter.MaxCallDepth`, whose comment has the arithmetic). That's above the 1,490 and 4,300 that 64 MiB gives a recursive Function uninterrupted, and holds a runaway to about 170 MB above idle in the IDE and 140 MB in a made EXE, reaching Error 28 in about 2.5 s (#3250's live recheck). **Divergence:** vb6.exe reaches 258,825 frames, so a program recursing more than 5,000 deep stops with Error 28 where vb6.exe would go on; a cheap frame, a bare recursive Sub, would get about 11,260 on the stack alone in Release. **Unwinding (#3247, #3250):** an error raised N calls deep cost N² to reach its handler, three ways. Every await rethrew it with the whole trace gathered below; each frame asking whether the error halts there scanned down to the trap again; and on 64 MiB, the continuations of frames the time slice had left waiting ran inline inside one another, each throw dearer than the last. Each procedure now throws a run-time error, a compile error found at run time, and Stop's and End's signal on with its own trace only; the trap a frame found is reused; and every 32nd procedure on the way down yields once. Error 28 from the cap now reaches a handler in Sub Main in about 1 s in a made EXE, where it took over a minute, and `Err.Raise` 1,200 calls deep in 0.9 s, where it took 18 s.
- **Declared-type coverage is Dim only** — #124 records a declared type for `Dim x As T` locals and module variables, and for array element types, which is what `TypeName`, the arithmetic ladder and coercion-on-store need. Not yet recorded, all measured rather than assumed: a **ByVal parameter** *arrives* correctly typed (`BindParameters` narrows it) but its slot carries no declared type, so re-assigning it inside the body drops back to the value's own subtype — `ByVal x As Long` reads `Long` on entry and `Integer` after `x = 3`. A **ByRef** parameter is fine, inheriting its caller's slot type, which VB6 guarantees matches. A **Function's return name** behaves like the ByVal case — `TypeName(G)` inside the body is `Integer` after `G = 3`, though the value the CALLER receives is right because `RunProcedure` narrows on the way out. `Static` is untouched. Each is the same one-line change at its own allocation site.


## Walled off (by design)

> **Audited 2026-09-02.** Every entry in this section was re-checked against the code it describes and the
> documents it cited. **Nine of the eleven former entries were not walls** — they were deferrals, or
> platform limits, filed here because a walled *diagnostic* inside them was taken to justify walling the
> whole feature. They have moved to **Deferred** and to **Platform limits** below.
>
> The citations were worse than the classifications: of roughly thirty, **two were exact**, three pointed at
> the wrong line, and about nineteen pointed past end-of-file or named sections that exist nowhere —
> `interpreter-advanced/spec.md` is 164 lines and was cited at 173, 180, 216, 219, 283, 287, 385, 389, 391,
> 393 and 394-397. `"Phase-2 Walls"`, `"Phase-3 Walls"` and `"Phase-4 Walls"` appear in **no file but this
> one**. The August OpenSpec migration rewrote the documents and the line numbers were never updated, so the
> section's whole justification apparatus referred to a filing system that no longer exists.
>
> The definition in this file's preamble was never the problem. Applied honestly, it evicts most of what was
> here.

What remains are boundaries in the real sense: each **relates two symbols without executing them**, which is
binding, which is the AST. Note the shape they share — in every case the *construct* is buildable and only
the *compile-time diagnostic* is walled. interpreter-core's "An error VB6 reports before running" scenario already prescribes the in-bounds
translation: raise VB6's error number at run time instead of before it.

- **Exposing a `Private Type` through a `Public` signature** — VB6 rejects at compile time a `Public`
  procedure whose parameter or return type is a `Private Type`. Deciding it means binding a signature to a
  declaration in another module without running either. The clearest true wall here.
- **`Property Let`/`Set` declaration consistency with `Property Get`** — Checking index counts, index types
  and value/return types relates two declarations to each other and needs neither to execute. The measured
  class Get/Let pairs can differ in the index's Optional modifier or default ([#6633](https://github.com/hexide-io/HexIDE/issues/6633)).
- **Interface conformance** (`Implements IFoo`) — **RESOLVED 2026-09-02 (#186); the reasoning below is why.**
  Deciding it *before the program runs* needs binding. **Checking it at all does not.** Both member tables are
  already collected by `PrePass`, so comparing them when a class is first instantiated is ordinary execution,
  and memoising per class makes it once-per-class. VB6's own COM substrate asks this question at runtime via
  `QueryInterface`; the compile-time check is a convenience over it. So what was ever walled is the *timing*,
  and interpreter-core's "An error VB6 reports before running" scenario prescribes the translation — which is exactly what shipped: HexIDE raises VB6's
  own message, verbatim, at first instantiation instead of refusing to build. A class never instantiated is
  never checked, which is the accepted error-on-a-path-never-taken divergence.
  **Measured 2026-11-08 (#3335):** vb6.exe refuses such a program. `/make` does, native code and p-code, and so does
  the IDE, before `Sub Main` runs, under every Compile On Demand setting. So this is a real divergence. It is kept
  because checking at load would relate two modules' member tables up front, which the pre-pass rule forbids. The
  measurements are in the oracle page `a-public-array-in-an-object-module.md`.
- **Public UDT members of a class or form (#3350)** — VB6 refuses these at compile time
  ([#3349's measurements](vb6-fidelity-oracle/a-public-array-in-an-object-module.md)). HexIDE raises the
  same message when allocating instance member storage, where the declared type is already resolved.
  An unused class or form is not checked: checking at load would bind the member to a Type before execution.
- **`LSet` between UDTs containing variable Strings, objects, Variants or dynamic arrays** — VB6 refuses
  at compile time; HexIDE raises 13 when the statement executes ([#2518](https://github.com/hexide-io/HexIDE/issues/2518)).
  Fixed Strings and plain-data UDTs copy their measured in-memory layout. An unused statement is not checked.
- **Default members of third-party COM types** — see Platform limits; the marker lives in a type library, not
  in any source HexIDE parsed. (For a `.cls` HexIDE *did* parse, collecting it is permitted — #174. The pre-pass retains its name and kind, including a property
  marked in its Let or Set and a variable marked with VB_VarUserMemId; async value reads now execute it. See
  [the attribute measurements](vb6-fidelity-oracle/attribute-lines-inside-a-procedure.md).)

## Platform limits (COM / OS / type libraries)

Real, hard, and **not** the language-analysis boundary. `CLAUDE.md` is explicit that COM/OLE is *"not
excluded — it is in scope but Windows-gated"*, so filing these as CST-vs-AST walls misdescribed them and
made them look permanent in a way they are not.

- **Locale compare platform limit ([#4151](https://github.com/hexide-io/HexIDE/issues/4151))** — StrComp with a compare of 3 or above uses Windows locale validation and collation on Windows and explicitly refuses elsewhere; ICU is not Windows collation. InStr implements only the locale IDs measured in #4151, including their distinct ß and Æ expansion choices, on every platform. Other IDs remain refused. Other expansion characters are unmeasured for these IDs and retain the existing text-search behaviour. InStrRev, Replace, Split and Filter retain their existing locale-ID refusals: they were not measured here. Measurements belong to [the oracle page](vb6-fidelity-oracle/option-compare-text-and-vb6s-text-compare.md), measuring PR #4188; the issue records the tables pending that PR.
- **Number separators ([#7648](https://github.com/hexide-io/HexIDE/issues/7648))** — On Windows, numeric text uses NLS
  decimal and group separators. Off Windows, it uses ICU, so a program can write a different separator or reject
  text VB6 accepts. Under ar-SA in the issue's WSL run, `CStr(1.5)` used U+066B and `CDbl("1.5")` raised error 13.
  The [VB6 measurements](https://github.com/hexide-io/HexIDE/pull/7659) gave `1.5` and 1.5 respectively.
- **Referenced library classes** ([#7120](https://github.com/hexide-io/HexIDE/issues/7120)) — an `As New` declaration
  delays construction until first read ([measured timing](vb6-fidelity-oracle/as-new.md)). That read, qualified
  `New` and `CreateObject` use a supplied factory or refuse with the unavailable class named. COM activation
  awaits the Windows runner (#7000, #7014). `GetObject` also needs COM support.
- **`ListImage.Draw` into an `hDC` the program's forms and pictures didn't give out**
  ([#4849](https://github.com/hexide-io/HexIDE/issues/4849)). A Form's and a PictureBox's `hDC` is a value from a table
  of the run's own, naming that object's drawing surface; there is no Win32 device context behind it. VB6 measured
  `Draw 12345, 0, 0, 0` with no error and nothing drawn, but HexIDE refuses any value its table never issued, with
  "ListImage.Draw into an hDC that this program's forms and pictures didn't give out is not implemented". It can't
  tell such a value from a real HDC, from a `Declare`'d `GetDC` say, which VB6 would draw into, and drawing nothing
  there would be a silent wrong result. 0, and a value the table issued that a `Cls`, a resize or an `AutoRedraw`
  change has since replaced, draw nothing and raise nothing, as in VB6: those are known to name no surface. Decided by
  the supervisor and hexide-mcp, 2026-11-19.
- **Default members and bang access on a COM receiver** (`rs!Field` on an ADO Recordset) — the default member
  is declared in a type library. The same syntax over a HexIDE-parsed class is a deferral (#174, #173).
- **COM-visible class instancing** (`VB_Creatable`, `VB_Exposed`, `VB_GlobalNameSpace`) — meaningful only to
  external COM clients. `VB_PredeclaredId` is **not** in this group: it is a marker in the class's own
  header, so collecting it is permitted, and it is how `Form1.Show` works without `New`.
- **OS automation** — `AppActivate`, `SendKeys`.
- **Where a form opens, under `--platform wayland`** — only the compositor places a window. Measured 2026-11-10 on GNOME 48: a
  form with `StartUpPosition` 0 and `Left`/`Top` of 9000/6000, of 300/300, and with `StartUpPosition` 2 opened at the same place
  (#868, #3576). X11, the default, and Windows honour all three. A program moving its form at run time is a separate defect on
  every backend (#852).

### A made program when the system ends it (#8606)

Windows shutting down or signing out, and Quit on a Mac, ask a made program's forms as VB6 does: QueryUnload with UnloadMode 2 on
every loaded form, then Unload. VB6 was measured at real restarts of Windows 11. Four differences stay:

- **Answered "yes, close" after the person has called the restart off, the program closes.** VB6's goes on. The runner isn't told
  that Windows gave up, and nothing is lost: the person has just answered.
- **With a `MsgBox` up, the program refuses in silence.** VB6 refuses too, with a box of its own that says "Cannot quit.". Windows
  names the program either way.
- **With an `InputBox` or a file dialog up, the forms are asked once it's gone,** even if the restart was called off meanwhile. VB6
  wasn't measured there.
- **On a Mac, a program whose forms have only Unload code isn't held, so that code doesn't run.** macOS calls the whole
  logout off at a program's first no
  ([Apple's guide](https://developer.apple.com/library/archive/documentation/MacOSX/Conceptual/BPSystemStartup/Chapters/Lifecycle.html), read and not tried),
  and a program that only saves its settings would stop every logout once.

### HRESULT descriptions outside Windows

[Issue #4730](https://github.com/hexide-io/HexIDE/issues/4730) records vb6.exe SP6 measurements
(native, p-code and IDE; oracle PR #4731). `Err.Raise` and `Err.Number` map HRESULTs as measured.
For retained negative numbers, Raise uses HelpContext 1000440 and `Automation error`.
On Windows, FormatMessage supplies the measured LF and system-message suffix, including its trailing space.
Other hosts return `Automation error` alone because Windows system messages are unavailable.
HRESULTs originating in real COM calls remain outside these measurements and retain existing behavior.
With Number initially zero, `Err.Raise &H800A0000` preserves Description and Source and leaves Number and
HelpContext zero ([#5977](https://github.com/hexide-io/HexIDE/issues/5977)). A prior nonzero Number remains unmeasured.
For nonnegative Raise inputs, only the measured 0, 65536 and 2147483647 now raise 5; other
unmeasured positive inputs retain existing behavior.

### Reclassified out of this section (2026-09-02)

Now **Deferred**, with the real work named. None needs a bound AST; each is unimplemented, awkward or costly.

- **Parameterized `Property Let`/`Set`** dispatch on class instances with indexes before the assigned value
  ([#177 measurements](https://github.com/hexide-io/HexIDE/issues/177), native and p-code; oracle PR #4042).
  Standard-module indexed Let dispatches through the procedure binder (#977); standard-module indexed Set
  remains unmeasured and refused. VB6 refuses the measured mismatches in index count, index type or value/return
  type at compile time. HexIDE runs them because the consistency diagnostic requires binding. One Optional index
  without a matching Get runs on class stores and standard-module Let. An omitted index takes its default or is
  Missing for a Variant without a default ([#6616 measurements](https://github.com/hexide-io/HexIDE/issues/6616)).
  Class Let also runs beside a Get of the same name, with each accessor using its own index declaration, including
  when their defaults or Optional modifiers differ ([#6633 measurements](https://github.com/hexide-io/HexIDE/issues/6633),
  oracle PR #6645). An index that the member doesn't take goes to what it holds (#8369). Omitting a required index on an early-bound read or store raises the existing run-time
  diagnostic. The corresponding late-bound errors and a class Set with an Optional index beside a Get are unmeasured.
  Class stores with a ParamArray index or multiple indexes including an Optional one remain refused.
  Parameterized default-member reads and writes run separately (#4606). A class's parameterized `Property Get` now
  passes its index arguments through the ordinary procedure binder (#741), including the surplus-argument
  compile error. A Collection's `Item` is separately implemented as an in-box object's member (#1471).
- **Fixed-length strings** (`Dim s As String * n`) — scalar module/local/Static slots now initialise to N NULs
  and coerce stores to their width, including Mid/LSet/RSet ([#179's measurements](https://github.com/hexide-io/HexIDE/issues/179),
  oracle PR #4019). Arrays and Type fields now retain their widths, ByRef String/Variant parameters copy in/out,
  and Get/Put omit the variable-string prefix for fixed Strings, Type fields and array elements. Binary array
  reads use existing bounds and zero-fill past EOF; Random dynamic arrays write a descriptor and read its
  bounds at the target width ([measured](vb6-fidelity-oracle/fixed-length-strings.md#arrays-of-fixed-length-strings-the-width-and-parameters-2026-11-19-179)).
  Whole-array copies, matching-width ReDim As and array parameters, numeric Const width conversions and
  measured ByRef type mismatches now run. Types containing arrays use the packed record layout measured in [#4925](https://github.com/hexide-io/HexIDE/issues/4925); double-byte code
  pages and Random Get into a fixed String array remain unmeasured and explicitly refused.
  Non-numeric String widths, unmeasured ByRef types and differing parameter widths remain explicitly refused.
  Fixed-string scalar parameter/return declarations report the measured compile errors. LenB’s subtype at widths other than the measured 5
  is unmeasured and keeps its existing behaviour.
- **Arrays OF a UDT, and array fields inside a UDT** — implemented (#178): elements own their fields,
  assignments copy every field deeply, and ReDim/Preserve/Erase and ByRef element locks follow the measurements.
  A matching ByRef array parameter shares the field, including a fixed-length String array
  ([#8045, measured native and p-code](https://github.com/hexide-io/HexIDE/issues/8045)). ReDim and Erase through
  the parameter reach the field, and ReDim of a fixed field raises 10. The parameter follows the array now held
  by the field during a call, including after `R = Q` replaces the record holding `R.D`. Replacing the whole record while the
  parameter holds a field of an array's element, of a `With` or of a nested record remains
  [#8031](https://github.com/hexide-io/HexIDE/issues/8031).
  Array fields have indexed reads/writes and whole-array store checks. Constant-expression Type-field bounds
  resolve in declaration order ([#4595, measured](https://github.com/hexide-io/HexIDE/issues/4595));
  Private Types allocated above their declaration in their own module or class resolve from Consts above the Type,
  including Consts below the variable and chains of preceding Consts ([#4734, measured](https://github.com/hexide-io/HexIDE/issues/4734), oracle PR #4800).
  A Public Type in a standard module follows the same rule, and a variable in another module or a class gets the Type's bounds
  in the measured allocation orders ([#4907, measured](https://github.com/hexide-io/HexIDE/issues/4907), [oracle PR #5023](https://github.com/hexide-io/HexIDE/pull/5023)).
  A `Public Type` or a bare `Type` in a class, form or UserControl whose `VB_Exposed` is absent or False is refused as the
  program loads, as vb6.exe refuses it ([#5042, measured](https://github.com/hexide-io/HexIDE/issues/5042),
  [oracle PR #5043](https://github.com/hexide-io/HexIDE/pull/5043) and [oracle PR #5053](https://github.com/hexide-io/HexIDE/pull/5053)).
  In a class whose `VB_Exposed` is True, allocating its own Public Type above the declaration remains explicitly
  not implemented (#4907).
  Inverted Type-field bounds report "Range has no values". Get/Put of Type arrays and array fields use their packed layout,
  with descriptors for dynamic fields even in Binary files ([#4925, measured native and p-code](https://github.com/hexide-io/HexIDE/issues/4925)).
  Get into a locked dynamic array of a Type raises 10 and leaves the array intact. Random Get advances to the next record.
  For the measured Binary rows, an explicit position left Seek at LOF + 1 and an omitted position left it unchanged.
  ([#7008, measured native and p-code](https://github.com/hexide-io/HexIDE/issues/7008))
  Binary and Random Get of a Type replace its dynamic Integer array field while an element is held ByRef
  ([#7008, measured L3 and L4](https://github.com/hexide-io/HexIDE/issues/7008)).
  Collection array fields As New instantiate on first read and recreate after Nothing; copies share only created instances.
  Object array fields start Nothing, check incoming types and share references on copy. Variant fields support successive
  array index groups; Integer/String fields with arguments report "Expected array" and the measured indexed Object/Variant
  cases raise 13, 91, 438, 451 or 344. An indexed Let through an As Object field holding a Collection
  reads Item first, so index 1 on an empty Collection raises 5 ([#5977](https://github.com/hexide-io/HexIDE/issues/5977)).
  The [2026-12-14 measurements for #4925](https://github.com/hexide-io/HexIDE/issues/4925) extend this to the measured
  scalar and nested Type field arguments, further indexed Variant Lets and fixed or dynamic stdole alias array fields.
  Variant fields read and write their tagged array records, and Put refuses Types with the measured alias fields as
  object references. Get into an alias array field, other scalar alias array declarations and unmeasured indexed Lets
  remain refused. Indexed reads of a Variant holding StdFont still differ from VB6. Get of a Type whose dynamic array
  field is locked (as during `For Each`) remains unmeasured and explicitly refused (#4925). ByVal UDT parameters are refused when a call
  binds them ([#4673’s measurements](https://github.com/hexide-io/HexIDE/issues/4673)); VB6 refuses the build, so one in a
  procedure that is never called goes uncaught here.
  UDT-to-Variant assignments remain a divergence from the compile refusals measured for #178.
- **`LSet` / `RSet`** — every String or Variant variable, array element and Type's field takes them
  ([#8404](https://github.com/hexide-io/HexIDE/issues/8404)), and a target VB6 won't compile raises its compile error when executed.
  `LSet` between plain-data UDTs copies the measured aligned layout, including fixed Strings,
  fixed arrays and nested types ([#2518](https://github.com/hexide-io/HexIDE/issues/2518)). Noncanonical Boolean
  bits remain explicitly not implemented; HexIDE stores Booleans as true/false. RSet between UDTs and
  String/UDT cross-copies remain unmeasured and refused.

- **Bang access** (`obj!key`) — **done for a Collection (#1471):** `c!key` is `c("key")`, `c![a key]` brackets a key
  with spaces, `!key` works inside `With c`, and `c!key = 1` is 424 (all measured). On a form it looks up a control
  through that form's Controls collection ([#2066](vb6-fidelity-oracle/a-forms-controls-collection-and-typeof-on-a-control.md#bang-access-on-the-form-2066)).
  [#6604](https://github.com/hexide-io/HexIDE/issues/6604) adds member access through `!Text1` within `With Me`,
  and member assignment through `Me!Text1`.
  [#6965](https://github.com/hexide-io/HexIDE/issues/6965) indexes a named control array in `p!Text1(0)` or
  `!Text1(0)` inside `With p`. Members and default assignment reach the selected element.
  [#8735](https://github.com/hexide-io/HexIDE/issues/8735) and [#8821](https://github.com/hexide-io/HexIDE/issues/8821) let a dot, another bang or an index follow one wherever an expression may stand.
- **Object-model class features** — `Friend` and same-project qualified `New` are runtime lookups, not
  analysis. **`With New` is done ([#4599](https://github.com/hexide-io/HexIDE/issues/4599)):** creation shares the `New` expression path; the statement frame releases the target at `End With` unless retained elsewhere ([measured lifetime](vb6-fidelity-oracle/class_terminate-lifecycle.md)). **`As New` is done (#435):** the object is made where the variable is first read, through the same request
  and retry that make a form's default instance (#822), including each element of an array `As New` ([#4150](https://github.com/hexide-io/HexIDE/issues/4150), [measured core rules](vb6-fidelity-oracle/as-new.md)). For Each does not make untouched elements; Set to Nothing and Erase release made ones. A Type's field makes its object on first use too (#1488);
  copying the Type shares the object. `With New` of an ordinary form follows the [measured lifetime](https://github.com/hexide-io/HexIDE/pull/7716).
  [#7121](https://github.com/hexide-io/HexIDE/issues/7121) still tracks `With New` of MDI forms and children,
  `As New` of in-box types and form names without a construction path, and reads for which the interpreter cannot make the auto-instance.
  **Class member visibility is checked at dispatch ([#6826](https://github.com/hexide-io/HexIDE/issues/6826)).**
  Friend previously followed Public visibility because a single project has no outside clients. The probe showed
  that calls and reads through Object or Variant raise 438 for Private and Friend members, including inside the class.
  An early-bound call or read from outside the class or through Me to a Private member raises VB6's compile error at execution.
  Friend members remain accessible through the class's own type within the project. A store into a
  member with no accessor for it runs its Get or Function, and the result takes the value ([#7910](https://github.com/hexide-io/HexIDE/issues/7910)).
  Early-bound Private access to another instance from inside its class remains unmeasured for this rule.
  [VB6 measurements](vb6-fidelity-oracle/a-classs-private-and-friend-members-called-from-outside.md).

### Found while auditing — bugs, not classification

- **UDT array stores and indexed fields (#178)** — fixed: whole-element stores use `CopyForStore` (already
  present before #178), array fields are included in deep copies, and indexed field writes retain their subscripts.
- **Several boundary throws carry no message at all** — against interpreter-advanced's *Unimplemented constructs SHALL be documented as boundaries*, which requires a
  boundary construct to *"fail clearly"*. The dialog then shows .NET's default "The method or operation is not
  implemented." in place of the construct's name.
  - **#181:** bang access in an array-result assignment target now names the unsupported construct. Collection
    bang reads and direct item assignments already have measured support (#1471, #1492); other generic
    refusals, such as unsupported ReDim targets, remain.
  - ~~**Nothing in `IDE/` catches `NotImplementedException`**~~ — **FIXED (#754).** A form's event procedures
    and `Sub Main` used to log it and nothing else, so the program stopped part way without a word. The run
    now ends and the runtime-error dialog says what HexIDE does not implement. It stays untrappable on purpose:
    an `On Error` handler that saw it could only carry on past a statement that never ran.

## Partial

- **An object in parentheses as an argument** ([#8106](https://github.com/hexide-io/HexIDE/issues/8106),
  [#8885](https://github.com/hexide-io/HexIDE/issues/8885)): `P (x)` gives P the value of x's default member, and 438 without
  one, when `x` is declared as an object. What comes in a Variant goes on as it is, as VB6 has it for a ByVal parameter. Still
  different: to a ByRef parameter VB6 reads the default member of a Variant variable, an element or a Type's field too, so
  `P (v)` is 438 there and runs here ([#8358](https://github.com/hexide-io/HexIDE/pull/8358) is about that), and a member's
  result declared `As Object`, `P (k.GetObj())`, goes on as the object, where VB6 reads its default member.

- **Pointer intrinsics** — `ObjPtr`, `StrPtr` and `VarPtr` return synthetic Long identities. The
  measured relations are in the [pointer oracle](vb6-fidelity-oracle/objptr-strptr-and-varptr-by-their-relations.md)
  and [oracle PR #7716](https://github.com/hexide-io/HexIDE/pull/7716). `VarPtr` identities for local
  Types are reclaimed when their calls end, and each program run has its own allocator. Fixed-string
  Type fields lack a consistent offset. Unmeasured arguments, conversions, temporary expressions,
  field and array layouts, and exhaustion of the synthetic range are tracked in [#7708](https://github.com/hexide-io/HexIDE/issues/7708).

- **Intrinsic control missing members** ([#1433](https://github.com/hexide-io/HexIDE/issues/1433),
  [#6607](https://github.com/hexide-io/HexIDE/issues/6607)):
  reads, Let assignments and calls reaching the shared unresolved-member fallback use the
  21 intrinsic controls' measured member inventory, embedded directly from
  `corpus/inbox-controls/typelib/VB6-members.jsonl` (oracle PR #5193).
  An absent name raises the missing-member compile error early-bound and trappable 438 through Object, Control
  or Variant. Known but unimplemented members, such as TextBox.LinkItem and hWnd on Frame and TextBox, refuse
  untrappably with their class and member name ([#7123](https://github.com/hexide-io/HexIDE/issues/7123)).
  Existing resolved members retain their dispatch, including hidden
  AddItem. Set assignments, UserControls, OCX controls and CallByName
  keep their own paths. A member a class or a form doesn't have raises 438 through Object or a Variant, read, set or
  called ([#7910](https://github.com/hexide-io/HexIDE/issues/7910)). The Timer member table raises 438 for missing members and the measured method calls, and
  scroll-bar BackColor and ForeColor raise 438 on reads and writes
  ([#7568](https://github.com/hexide-io/HexIDE/issues/7568), [oracle PR #7682](https://github.com/hexide-io/HexIDE/pull/7682)).
  A Let of a form into a Timer's Parent raises 450 where VB6 raises 13, or a compile error early-bound; other
  unmeasured Timer accesses refuse ([#7704](https://github.com/hexide-io/HexIDE/issues/7704)).
  Runtime GetIDsOfNames acceptance beyond the recorded probes remains unmeasured.
  See the [oracle](vb6-fidelity-oracle/a-controls-name-and-index-at-run-time.md#a-member-no-object-has-late-bound).

- **Standalone `PropertyBag`** ([#4680](https://github.com/hexide-io/HexIDE/issues/4680), oracle PR #4686) supports the measured scalar, Byte-array and Nothing values and VB6 Contents layout. The measured standalone StdFont streams now persist ([font stream oracle](vb6-fidelity-oracle/a-propertybag-at-run-time.md), plus [#4741’s 2026-11-20 comment](https://github.com/hexide-io/HexIDE/issues/4741)): requested fields survive writes until a property read realizes them. Unmeasured font streams/realization combinations remain explicitly unimplemented; a placed UserControl now reads its own saved `.frm` text with the measured F5 scalar types, first duplicate, defaults and case-insensitive names ([#4741’s 2026-11-23 comment](https://github.com/hexide-io/HexIDE/issues/4741)). Saved bags exclude extender lines and keep `_ExtentX`/`_ExtentY`. Writes during ReadProperties raise 425 and Contents raises 70. At runtime Load, the template’s WriteProperties supplies a fresh bag with the measured values ([#6800](https://github.com/hexide-io/HexIDE/issues/6800)). The measured Arial 12 Bold Italic block reads as a Font built from its saved fields ([oracle](vb6-fidelity-oracle/a-usercontrols-own-propertybag.md#a-font-block), #5533). Writes of a Font from a saved block into a standalone bag are unmeasured and remain refused. Non-String names, argument counts, `.frx` references and unsupported property-block shapes remain refused (#4741). Designer saving/WriteProperties and the made-EXE build-time pass (#5508) remain unimplemented. The standalone measurements in #4741 support Error SCODE entries, verbatim UTF-16, VB name conversions, default conversion/comparison, early-bound compile errors at execution, late-bound 438/450/451 and atomic Contents type mismatch (p-code). [The 2026-11-30 measurements](https://github.com/hexide-io/HexIDE/issues/4741) (oracle PR #5892) add single-subscript early-bound Contents (9 outside the bounds), Byte-array and default-member names, 13 for Error names, 91 for Nothing names, and compile errors for typed Long-array and Collection names and Private UDT values. Boolean String defaults compare as "-1"/"0". The measured Byte-array, object and Error defaults compare without substituting an object's default member. Empty and measured 24-bit BMP picture streams preserve their exact bytes. Other picture formats, other persistable objects, distinct-array comparisons and other unmeasured conversions remain refused. Error 330 carries VB6's measured description. Its failed write leaves the bag intact, including subsequent writes. The eight-byte stream from VB6’s failed-write defect remains refused.

- **Source-class default members (#174):** async scalar reads execute the collected Function, Property Get or
  variable, including Let, ByVal scalar arguments, operators, builtin value arguments, conditions, Select Case,
  For bounds, Print and array subscripts. Measured Function/Variant `Format`, `Abs` and `Not`, and Function
  Case values against Empty/Null, raise 450. `CVar`, TypeName, IsObject and ByVal Variant keep the object.
  [Value measurements](vb6-fidelity-oracle/an-object-used-as-a-value.md),
  [CVar](vb6-fidelity-oracle/cvar.md), [subscripts](vb6-fidelity-oracle/subscripts-bounds-and-a-method-called-from-class_initialize.md).
  Parameterized Function/Get default reads and Property Let writes now run through variables, class fields,
  indexed results and parameterless class-returning procedures ([#4606 measurements](https://github.com/hexide-io/HexIDE/issues/4606)).
  [#4747 measurements](https://github.com/hexide-io/HexIDE/issues/4747) add missing-default error 438,
  early-bound Sub/typed-field compile errors, late-bound Sub execution, early-bound Variant-array indexing
  (writes check a copy without changing the field), scalar/Empty error 13 and late-bound variable error 451.
  Get-only/Function assignments execute the member then raise 424 early-bound or 451 through As Object. Held in
  a Variant, an assignment through a default Sub or Function raises 450 without calling it (measured).
  Assignments through object-returning defaults follow the measured rows
  ([#4906](https://github.com/hexide-io/HexIDE/issues/4906)). An early-bound default declared As Object or
  As Variant whose object can't take the Let and default members without a value still refuse naming #4906.
  Returned variable, Function or Sub defaults and Get-only
  defaults requiring arguments also remain refused, as does unavailable default storage.
  Indexed variables holding built-in objects follow [#4906's measured rows](https://github.com/hexide-io/HexIDE/issues/4906).
  StdFont reads Name and a Let raises 451 through its own type or As Object, 450 through a Variant.
  Late-bound reads and Lets raise 9 for a missing form control index, 344 for a non-array control,
  438 for App, Screen or Clipboard, and 451 for Err. A direct indexed App read raises 438.
  Indexing a non-array TextBox through its form gives the measured compile errors for read and Let.
  Existing form control indices and unmeasured built-in objects still refuse naming #4906.
  A Let of Nothing is 91 ([#5083](https://github.com/hexide-io/HexIDE/issues/5083)). Object argument/value
  evaluation order retains today's behaviour, unmeasured.
  No-argument Lets into class/Object variables, class fields, With members and object-array elements now call
  the held class's default Property Let or store into its Variant default field, preserving the object
  ([#4694 measurements](https://github.com/hexide-io/HexIDE/issues/4694)). Get-only and Function defaults raise
  the measured early/late-bound errors. UDT fields holding project-class objects and the remaining object-array
  element cases (including Nothing, no default, Sub or typed-field defaults) retain today's behaviour, unmeasured.
  Typed UDT TextBox/StdFont fields write Text/Name through Let and raise 91 while Nothing
  ([#3924 measurements](https://github.com/hexide-io/HexIDE/issues/3924)).
  Still refused naming #174: a Sub default used as a scalar, a member requiring arguments used without them,
  nested scalar defaults, typed Function Format/Abs and later Format arguments (unmeasured), and no-argument
  writes through variables or class fields to Sub or typed-field defaults (unmeasured). Synchronous Join/Filter reads,
  `IndexResult` and `FieldElement` subscript conversion retain their refusals; the Immediate window still
  refuses calls into the program. Array bounds and control-array indexes remain unmeasured with defaults.

- **RichTextBox document members (#1100)** — a minimal form runs with code-driven text, RTF, selection,
  character formatting and paragraph alignment. Non-Null SelColor reads refuse because the measured unsigned
  Long Variant subtype (19) has no Vb6Value representation; mixed colours read Null and colour assignments
  work. Unmeasured RTF conversions refuse rather than invent font metadata or lose insertion formatting.
  Saved RTF round-trips, typing/editing shortcuts and character drawing work. Box drawing now uses saved
  background/border settings and greys disabled text/background; Enabled works at runtime, and
  Appearance/BorderStyle reject writes with 383. Paragraph drawing, keyboard selection and other runtime
  members remain deferred; `MISSING_LANGUAGE.md` lists each boundary.

- **Module/class member visibility enforcement (Private)** — **#2121:** the measured scalar assignment
  `Me.mN = 5` to an explicitly Private class field raises "Method or data member not found" at execution.
  Private module procedures are hidden from other modules in both qualified and unqualified dispatch.
  A standard module's Private variables and constants are hidden from bare names in other modules (#880).
  Private class method calls and property reads follow the measured cases in #6826 (see *Object-model
  class features* above).
- **ReDim Preserve / non-simple targets / ReDim-as-declaration** — plain ReDim of a declared var works (`VisitRedimStmt`), with Preserve and procedure-local declarations implemented below; non-simple targets remain partial.
  - **FIXED (#1459): ReDim Preserve** keeps the elements in range and changes only the last dimension's upper bound, with every
    refusal VB6 makes measured and matched; the oracle's "ReDim Preserve" has the rows. Non-simple targets remain partial.
  - **FIXED (#1495):** plain ReDim declares a procedure-local dynamic array, with the As or DefType element type,
    even under Option Explicit; Preserve never declares ("Variable not defined"). See
    [the measured issue](https://github.com/hexide-io/HexIDE/issues/1495). The implicit-Variant read before ReDim,
    later Dim duplicate diagnostic and module-level diagnostic remain unchanged; see `MISSING_LANGUAGE.md`.
  - **Fixed arrays done (#873):** `Dim a(N)` marks its slot fixed (`ExecutionState.MarkFixedArray`). ReDim of one named directly is VB6's compile error "Array already dimensioned", raised as the ReDim runs (the run-time translation interpreter-core's "An error VB6 reports before running" scenario prescribes, so it was never walled). Through an array parameter or an untyped one it is VB6's run-time 10, and through a `v As Variant` given an array too, since #970 makes it share the caller's slot.
- **Array-to-array assignment copy & typed/element ByRef passing** — whole-array ByRef (untyped) aliases correctly and For Each works, but `b=a` aliases instead of copying, and `Foo a(1)` copies instead of ByRef. Only the element-ByRef leg is documented (interpreter-advanced Phase-2, interpreter-core "Out of Phase 1").
  - **FIXED (#970): copy on assignment.** A Let, an element Let, a ByVal argument and a For Each variable copy the array, a ByRef `As Variant` shares it, the copy holds the objects it shares, and a fixed array given an array is VB6's compile error, or 13 through a parameter. All measured; the oracle's "Arrays copy wherever VB6 stores one" has the rows.
  - **`Foo(a() As Long)` shares its caller's array since #873 (#849),** where it dropped the `()` and copied.
  - **FIXED (#1455): `Foo a(1)` passes the element by reference,** as VB6 does, so `Swap a(i), a(j)` swaps. The subscripts are
    evaluated at the call, and the array is locked until it returns: ReDim, ReDim Preserve, Erase and a store into the array's
    variable raise 10. All measured; the oracle's "An array element passed ByRef" has the rows.
  - **FIXED 2026-08-03: `Set arr(i) = obj`** (object into an array element — e.g. a fleet of objects) now works, with the store as a **counted** reference (AddRef the element so an object held only by the array stays alive after the local that created it drops; the old occupant is released). Surfaced by the Battleship challenge (see the object-model milestone in ROADMAP) and cross-validated against `vb6.exe`. A local object array's elements are released at `End Sub` since #970, as VB6 does (measured). Residual divergence: a `ReDim` without `Preserve`, and `Erase` of a fixed Variant array, don't release the objects they discard, so their `Class_Terminate` never runs ([#7929](https://github.com/hexide-io/HexIDE/issues/7929)), and a module-level array's objects wait for program end (like module globals). When a Sub Main program returns, those holds are released before default forms ([#1490](https://github.com/hexide-io/HexIDE/issues/1490), measured shutdown probe); a program whose startup object is a form is unchanged.
- **Array error fidelity** — element index-out-of-range correctly maps to Error 9, and Array()/Option Base remains a documented deferral. Join/Filter now reject allocated arrays other than one-dimensional String or Variant arrays with 5/13 respectively (#875), measured natively and in the VB6 IDE; unallocated arrays retain their empty results.
  - **FIXED (MED batch + LOW crash pass, 2026-08): bad-dimension/undimensioned LBound/UBound** now maps to Error 9 (was a raw `ArgumentOutOfRangeException`), and **dimension-count mismatch / access of an undimensioned dynamic array** (`a(0)`, `Set a(0)=obj`) now raises a trappable **Error 9** (`VBArray.GetValue`/`SetValue` were throwing an uncatchable `VBCompileErrorException "Dimension doesn't match"`). Oracle-pinned (`vb6.exe`: undim set/get = ERR9); regression in `ErrorFidelityTests`.
- **Local assignment coercion, IsMissing, Overflow (Err 6)** — coercion-on-store works at function-return and ByVal-param sites, and at Let assignment too: `ModuleExecutionContext.TryUpdateVariable` coerces every write to a declared slot (noticed while updating #774; this entry had said Let was deferred); Err 6 raised on most overflow paths but CCur/CDec huge-double (VbNumeric.cs:213) leaks a raw .NET exception (undocumented); IsMissing is registered (`VB6BuiltIns.Inspection.cs`, #866). Let-coercion documented at MISSING_FEATURES.md; residual conversion exception leak undocumented.
  - **FIXED (MED batch + LOW crash pass, 2026-08): CDate numeric-out-of-range → Err 6; DateAdd overflow → Err 5; TimeSerial overflow → Err 6.** These leaked uncatchable .NET exceptions (`ArgumentException`/`ArgumentOutOfRangeException`); all three are now trappable and oracle-pinned (`vb6.exe`: DateAdd = ERR5, TimeSerial = ERR6 — verified distinct). **Residual approximation gap:** VB6 coerces `DateSerial`/`TimeSerial`/date-part args to `Integer`, so it errors at ~±32768; the interpreter coerces wider and only overflows the DateTime range far later (e.g. TimeSerial errors at ~1e8 hours, not ~32768) — the crash is gone but the out-of-Integer-range *rejection point* differs. Approximation-only, not scheduled.
- **Null & numeric-String Variant propagation in relational/logical operators** — Null propagation implemented for arithmetic, `=`, `<>`, `^`, `&`, Not, Eqv, unary minus, but `< > <= >=` still throw TypeMismatch on Null. (String/number comparisons now follow the measured typed/Variant rules in [#211's oracle](vb6-fidelity-oracle/a-string-compared-with-a-number.md).)
  - **FIXED ([#5876](https://github.com/hexide-io/HexIDE/issues/5876)):** And, Or, Xor and Imp now use the measured Null rule at run time and in `#Const`. A Null result used in `#If` raises “Invalid use of Null” there. VBA7 LongLong beside Null is unmeasured and keeps its existing path.
  - **FIXED ([#5914](https://github.com/hexide-io/HexIDE/issues/5914)):** And, Or, Xor, Not, Eqv and Imp round Date serials and numeric text half to even to Long. And, Or, Xor and Imp convert the other operand before applying their measured Null rules. Numeric text is read in the program's locale and raises Overflow (6) if it rounds outside Long. Text that cannot be read as a number raises Type mismatch (13).
- **MsgBox / InputBox extended arguments** — core prompt/icon/button/result-mapping and InputBox title/default work. **MsgBox Title is fixed (#131, 2026-09-01)**: it used to be hardcoded `""`, so every message box was captionless however it was called; both intrinsics now pass `null` for an omitted title and the supplied string otherwise, keeping VB6's distinction between omitted (takes the application name) and explicitly empty (stays empty). The omitted-case default is now `App.Title` (#136, 2026-09-01); a host-supplied distribution title is the last resort for a program with no project behind it (#4250). Button captions come from Windows on Windows and are English elsewhere, independent of the IDE pack. Whether VB6 follows Windows UI language remains unmeasured: the [oracle machine](vb6-fidelity-oracle/rgb-qbcolor-and-msgboxs-style.md) runs English Windows (decision and native caption measurements in [#4250](https://github.com/hexide-io/HexIDE/issues/4250)). MsgBox right-aligned text and mirrored content flags now work (#3014, measured in #3958); Windows RTL program boxes now request `WS_EX_LAYOUTRTL` for the title bar (#3973). Live on Windows at 150%, the frame and content mirror as VB6's do, and a click on each button, delivered with the client coordinates Windows sends, returns that button; Linux/macOS title bars remain window-manager-owned and unchanged. A MsgBox now holds every loaded form's native window and routed input against clicks through owner hide/show, with counted holds independent of Form.Enabled ([#834](https://github.com/hexide-io/HexIDE/issues/834), [compiled-program measurements](vb6-fidelity-oracle/rgb-qbcolor-and-msgboxs-style.md#a-message-box-is-modal-to-the-whole-program-2026-11-21-834-sp6)); Timer scheduling remains unchanged (#5491). Default-button focus, Enter and Escape now work on complete presses (#827, [oracle](vb6-fidelity-oracle/rgb-qbcolor-and-msgboxs-style.md#enter-escape-and-the-default-button-bits-2026-11-21-827-sp6)). Modality/help bits + InputBox xpos/ypos/helpfile/context remain ignored (VB6BuiltIns.cs). (Cancel-vs-empty-OK is NOT a gap — VB6 also returns `""` on Cancel.) MISSING_FEATURES.md marks it Partial.
- **Err object completeness** — error handling is Done and tested (incl. Error 20 for bare Resume, contra the candidate), and since #2527 Raise takes HelpFile and HelpContext, Err has HelpFile, HelpContext and a read-only LastDllError (`VbErr.cs`), and Err clears on Resume, on leaving a handler, and at every On Error; correct Resume-after-trapped-fault is still absent. VB6: Err has all those members, Raise takes 5 args, auto-resets after Exit/Resume Next. MISSING_FEATURES.md's interpreter rows record the built scope.
- **Runtime forms/controls surface** — a real subset works (~13 controls, Load/Resize/Click/Change/Timer, AddItem/RemoveItem/Clear, ListCount and List(i)), but other control methods throw. Printer exposes its measured defaults and text layout on a PDF device. Device settings can be written before output on each page. Turning on TrackDefault with a document open is refused because the measured VB6 call crashed. Saving and graphics remain deferred ([#7107](https://github.com/hexide-io/HexIDE/issues/7107), [oracle PR #7299](https://github.com/hexide-io/HexIDE/pull/7299)). Since this was written: mouse events carry Button, Shift, X and Y (#974), the menu bar is built and menus are named in code (#1126), Screen is seeded (#2431), Clipboard has its text operations (#1156), and App landed in #136. Most gaps catalogued (MISSING_FEATURES.md + interpreter-advanced E1); event args / Controls collection / runtime menus undocumented.
  - ~~**Control arrays collapsed to one variable**~~ — **DONE 2026-08-10 (both phases).** Same-`Name` controls with distinct `Index` load as a `ControlArrayGroup` (bound to the shared name as a `CSharpProxyObject`): `Command1(i)` indexes it (missing element → **Err 340**, oracle-pinned), `.Count`/`.LBound`/`.UBound` work, a shared `Command1_Click(Index As Integer)` receives the fired element's `Index`, and Locals expands the group to its elements. **Phase 2 — runtime `Load`/`Unload`:** `Load Command1(i)` clones the lowest-index element into the live canvas forced `Visible=False` (oracle: loaded elements start hidden), wires events, stamps `Index`; `Unload` reverses. Distinct oracle-pinned errors: `Load` an existing index → **360**, `Unload` a design-time element → **362**, `Unload`/index a missing element → **340**. Live-verified + unit-tested (14 `ControlArrayTests`). Whole forms load and unload too: `Load Form2` loads it hidden (#822) and `Unload Form2` unloads it (#973), refusing only where the host has no forms service. **#807 fixed:** `Load` copies the live template's run-time properties, including the measured Label colours, caption, geometry, Tag, Enabled, FontBold and Alignment, and TextBox Text ([oracle](vb6-fidelity-oracle/control-arrays.md#which-run-time-values-load-copies-2026-11-21-807-sp6), PR #5188). Name, Index, Visible and TabIndex are not copied; properties unavailable at run time keep their `.frm` values. Menu, UserControl and Line loading were outside #807. A running TextBox now exposes `MaxLength` and `Locked` (#5300). `Load` uses their saved values. FontSize substitution, loaded TabIndex, nonzero lowest indices and properties without a `.frm` counterpart remain outside #807. [#7880](https://github.com/hexide-io/HexIDE/issues/7880) measures loaded TextBox, Label, CommandButton, Frame, CheckBox, ListBox and TreeView elements taking the next TabIndex, and Unload closing the gap left by a loaded TextBox or Label. The `Controls` collection + container-child nesting remain separate gaps.
  - **Container and Parent reads (#2064):** a visual control's Container returns its Frame, PictureBox or form;
    Parent returns its form, including for a nested control. Both are objects. Assigning Container remains
    unimplemented: no measurement of `Set c.Container = Frame1` was supplied. Timer/Data Container errors
    remain unexplained and unchanged. Container/Parent on controls added at run time remain outside this
    slice. Menu Container was not measured here.
  - **Assigning to a control property converts** to the property's type, with VB6's range checks (#768, #774). Palette colours retain their OLE Long and paint their low RGB bytes (#786; [measurement](vb6-fidelity-oracle/assigning-to-a-control-property.md#what-a-palette-colour-paints-as-2026-11-21-786-sp6)). Refused as
    not implemented rather than answered wrong: an array or an unsupported control on the right (#790). Part of [#790](https://github.com/hexide-io/HexIDE/issues/790) now dispatches intrinsic Let reads/writes through Text (TextBox/ListBox/ComboBox), Caption (Label/Frame), Value (CommandButton/CheckBox/OptionButton/scroll bars), and Shape, as [measured](vb6-fidelity-oracle/a-control-where-a-value-is-wanted-is-its-default-member.md#each-intrinsic-controls-default-member-2026-11-21-790-sp6). [#5549](https://github.com/hexide-io/HexIDE/issues/5549) reads an empty PictureBox as Long 0. Let also reads and writes Timer.Enabled and Line.Visible. [#8114](https://github.com/hexide-io/HexIDE/issues/8114) writes them all the same through a form, a control array, a field, a Type or an array of objects, as [measured](vb6-fidelity-oracle/a-control-where-a-value-is-wanted-is-its-default-member.md#a-control-set-through-its-form-a-field-or-an-array-2026-12-24-8114-and-790-sp6); `k.Box = 5`, where Box is a Property Get giving a control, and `P.F1.Text1 = 5` with the project's name in front, are still refused. An empty Image reads as Long 0 in Let, directly or through As Object. Defaults for PictureBox or Image with a picture present, default writes to PictureBox or Image, and defaults for Menu, Data and OLE remain refused. `Print #`, `Debug.Print`, Immediate `?`, `Write #` and `&` now read the modeled defaults ([#5385 measurements](https://github.com/hexide-io/HexIDE/issues/5385)). Arithmetic, comparison, bitwise, Like, Not and unary negation also read modeled defaults ([#5504 measurements](https://github.com/hexide-io/HexIDE/issues/5504)). [#8112](https://github.com/hexide-io/HexIDE/issues/8112) reads the same defaults, with Timer, Line, an empty Image and the file controls, wherever else a value is wanted: functions, conditions, loop bounds, Select Case, subscripts, typed parameters, methods and properties. A class
    instance on the right reads its default at the async Let boundary (#174), or raises 438 if it has none;
    synchronous coercion still refuses defaults, and Err stands for its Number (#840). A control's
    `Tag` stores a String since [#7539](https://github.com/hexide-io/HexIDE/issues/7539). Early-bound `Tag` and
    other bound String properties keep their declared type in `Select Case`, including TextBox `Text` and
    `SelText`, and ComboBox and ListBox `Text` and `List(i)`. Reads through `As Object`, `As Variant`,
    `As Control`, a form's `Controls(name)` or `Controls.Item(name)` (including when held `As Object`),
    its `For Each` variable declared `As Control` or `As Variant`, and a named or indexed control
    reached through `As Form` yield Variants. So do reads through a UDT field or array element
    declared `As Object`, `As Variant` or `As Control`, and `CallByName` with `VbGet`, including
    ComboBox `Text`. A variable, parameter, field, array element or Function result declared as a
    specific class reads early-bound. This includes `As New` fields, `WithEvents` variables,
    omitted optional parameters and reads of a Function's own return slot. A ParamArray element
    and a Collection item read late-bound. A read whose declaration HexIDE does not recognise
    keeps its earlier binding. A form's own variable or getter holding a control reads late-bound through
    `As Form`, but its other members' binding there is unmeasured. A Variant holding a `Label()` still raises 13
    when assigned to an `As Object()` Function's return slot, which is unmeasured in VB6
    ([#7677](https://github.com/hexide-io/HexIDE/issues/7677)). A Function's
    array result indexed directly also reads late-bound, regardless of its declared element class.
    A control reached through a generic `As Form` array element, `ByVal` parameter or Function result
    reads late-bound, as does a control-array element reached through a `Controls` lookup or
    generic `As Form`. So do `ByVal` parameters and Function results declared `As Control`,
    and named or indexed controls reached through a `ByRef` alias of an `As Form` array element.
    `As Control` fields and array elements carry their declaration through a `ByRef` alias even when
    unset. The `As Control` or `As Form` parameter also reads late when called with a named control,
    `Me` or a form's default instance. A control-array group held as `Object` or `Variant` reads late
    through its default index and `.Item`.
    A Variant holding an object array copies into any declared dynamic object array, including a Type
    field, without checking elements' classes. The copy uses the destination's binding and copies
    unset elements as `Nothing`. An `Integer()` or
    `Variant()` held in a Variant raises 13 and preserves the destination
    ([#7539 measurements](https://github.com/hexide-io/HexIDE/issues/7539),
    [#7564](https://github.com/hexide-io/HexIDE/issues/7564), [oracle PR #7561](https://github.com/hexide-io/HexIDE/pull/7561)).
    **Divergence:** after a Variant copies a `Collection()` into a `Label()`, reading `Tag` through the
    destination raises 438 in HexIDE. Both the native and p-code VB6 builds crashed in the measured n3 case.
    Scalar fields of a `Type` declared as a control class or a project form, `VB.`-qualified array fields and `CallByName` with call
    type 3 follow the same rule since [#7624](https://github.com/hexide-io/HexIDE/issues/7624). Hex/octal String widths and
    a trailing `&` now follow the measured conversions (#788). Positions are whole twips, in the container's ScaleMode, since #933 (#791). A colour read in code is the Long, since #789. Detail
    and measurements: `vb6-fidelity-oracle/assigning-to-a-control-property.md`, "HexIDE, after #774". Reversed scroll bars now preserve their loaded Value and map thumb positions in reverse (#787).
  - ~~**A running form's `Me.Tag` leaked the runtime's internal show-completion object**~~ — **FIXED 2026-08-10.** `VBLoader.RunForm` used to park its show-completion `TaskCompletionSource` in the form window's Avalonia `Control.Tag`, which backs the VB6 `Tag` property, so `Me.Tag` (and the Locals property surface, D7) read back `"System.Threading.Tasks.TaskCompletionSource"`. The handler now captures the `tcs` in its closure (recovering the window from `sender`, since the `out` window can't be captured) instead of round-tripping through `Tag`. Surfaced by the P8/D7 Locals property surface; live-verified (run → stop → re-run cycle intact, `Me.Tag` now reads the interpreter's Tag default). **Residual, since fixed (#774):** an unset `Tag` read back `Null`, not VB6's `""`, for forms and child controls alike. A running program now reads `""`; the slot itself is still null, so the debugger's Locals window shows it as such.

- **Parse nesting depth (#3210, runtime slice)** — runtime module parsing (SLL and LL), PrePass,
  Immediate-window parsing and SyntaxChecker run synchronously on a dedicated **64 MiB** stack, joined by
  the caller. The parser's count is derived from that stack and the issue's measured per-rule costs,
  with a 3x margin, plus a physical stack probe. A token-level parenthesis check uses the measured
  3.6 KB/pair cost with a 2x margin before ANTLR prediction can allocate for an oversized expression.
  A reverse End If/If token balance similarly refuses a proven excessive block depth, with a 3x margin
  on the measured 2.8 KB/block cost; inline If tokens can only reduce this conservative balance. This lifts the runtime's old 300-rule parse bound;
  prediction cost is also bounded for the reference nested-If shape: #3210 round 2 factors
  `ifBlockBody` and groups adjacent module statements into one block. Previously the body decision
  scanned through every nested body (40,300 lookahead operations at 100 blocks; 641,200 at 400), while
  block continuation built 809/3,209 DFA states. Both decisions now use at most two tokens of lookahead
  and five/three states respectively, independent of these depths. No extra time-based depth cap is
  imposed; the stack-derived bounds remain. See the [profile and cold-parse measurements](../scripts/probes/issue-3210/block-cost.md).
  Execution stays on its caller's thread, the UI thread, and retains its Error 28 stack checks. Since
  [#3228](https://github.com/hexide-io/HexIDE/issues/3228), that thread has a **64 MiB** stack on Windows and
  Linux; macOS keeps its first thread's 8 MiB. Before, Windows' UI thread had the apphost's 1.5 MiB, where a
  fresh thread raises Error 28 past about **419** nested If blocks and **2,057** nested parentheses, and the
  IDE has used 26 to 28.5 KB before VB code starts.
  Cold parsing on Windows after round 2: 7,227 nested If blocks in 0.32 s, adding about 25 MiB. The round 3 Linux 8 MiB uninterrupted execution probe passed **2,827**
  nested If blocks and raised Error 28 at **2,828**, each endpoint repeated twice, with both execution
  probes intact ([measurement PR #3216](https://github.com/hexide-io/HexIDE/pull/3216)). Timer yields and
  debugger suspension can release the synchronous stack, so this is a probe result, not a fixed F5 limit.
  Conditional-compilation's finished-expression check remains 300, and the
  server still has its old parsing and visitor bounds: these are remaining parts of #3210. The
  [measured parenthesis reference](vb6-fidelity-oracle/long-lines-line-continuations-and-long-expressions.md)
  and [issue measurements](https://github.com/hexide-io/HexIDE/issues/3210) supply the acceptance depths;
  they are not limits invented by HexIDE. Long left-associated expression chains still reach the
  execution stack checks (#1893/#1930); see [the probe matrix](parse-depth-probes.md).
  For #3210's physical parser backstop, .NET 10.0.14 CoreCLR reserves 128 KiB on 64-bit hosts and 64 KiB
  on 32-bit hosts in `TryEnsureSufficientExecutionStack`; see
  [`threads.cpp`, `MinExecutionStackSize`](https://github.com/dotnet/runtime/blob/v10.0.14/src/coreclr/vm/threads.cpp#L6084-L6101).
  This is unwind headroom, not a measurement of every ANTLR prediction path.

## Fixed since the audit

Entries the sections above once held, fixed since the 2026-08-03 audit, and not counted in the header. Each keeps
its text as it stood when it moved, after the name of the section it came from. A change that fixes an entry
moves it here (#3364). The *Missed* section keeps its own fixed entries, as the record of how it was cleared.

- *Other:* ~~**Parameterless `Left` sharing the library name (#741, oracle TE_01):** with
  `Function Left() As String: Left = "noparams"`, VB6 answers `"a"` for `Left("abc", 1)`, passing over
  the user function to the library. HexIDE raises the compile error "Wrong number of arguments or invalid
  property assignment" as the statement executes. VB6 does not give parameterless `Right` the same
  treatment; the difference is **unexplained**. This deliberately refuses a valid program rather than
  returning a wrong value. Parameterless Variant/object result indexing remains supported (#1476).~~
  **FIXED ([#7582](https://github.com/hexide-io/HexIDE/issues/7582)):** the measured `Left` and `Left$`
  calls with two arguments reach the library. Bare `Left` still calls the project's function.
  [SP6 measurements](vb6-fidelity-oracle/a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left.md#other-library-functions-beside-a-parameterless-project-function-of-the-same-name-2026-12-22-7582-sp6)
- *Corrections after the audit:* ~~**Numeric line labels** (classic `10  Print "x"` / `GoTo 10`) do **NOT** work — the audit missed this.~~
  **Done (#197).** A bare line number now parses as a label and `GoTo 10` reaches it, pinned against vb6.exe
  (`NumericLineLabelTests`). The audit had missed it: the grammar's `lineLabel` was `ambiguousIdentifier COLON`,
  so `GoTo <number>` raised "Label not defined". (Related: `Erl` runs since #2528, and a number on a closing line parses since #2529.)
- *Deferred:* ~~**Registry settings** (SaveSetting/DeleteSetting statements + GetSetting/GetAllSettings functions)~~ — run since #1562, as vb6.exe measured: in the registry key VB6 uses on Windows, and in a file under stock HexIDE’s configuration directory elsewhere, shared across brands and made EXEs unless `--user-data-dir` redirects the run ([#4070](https://github.com/hexide-io/HexIDE/issues/4070), measured in [oracle PR #4072](https://github.com/hexide-io/HexIDE/pull/4072)).
- *Deferred:* **End** — FIXED (#775): it ends the program where it stands. This row used to say VB6's `End` fires `Class_Terminate`; measured on vb6.exe, it fires none, and no form raises QueryUnload, Unload or Terminate either (`vb6-fidelity-oracle/end-fires-no-class_terminate.md`, *End*). **`Stop` is implemented** (breaks into the debugger in the IDE; raises `StopExecutionSignal` headless) — this row said otherwise until 2026-09-02.
- *Deferred:* ~~**A label sharing its line with a construct TERMINATOR** (`Cont: Next i`, `Fin: End If`, `Alt: Else`) — the construct parses and the module loads, but the name is not a jump target, so a `GoTo` to it raises "Sub or Function not defined". Measured legal in VB6 (corpus `line-labels/label-immediately-before-a-loop-terminator`, `separator-vs-label/label-before-end-if`, `label-before-else`). **This is the tree-walking limit, not the label-registration defect fixed in the line-head work**: a label sharing its line with a STATEMENT now registers correctly, but `Next` is not a statement in the body block — it is the tail of the `forNextStmt` rule — so jumping to it means resuming in the middle of a statement the walk is already inside, which is the same wall as GoSub/Return. Same for `End If` and `Else`. A label ALONE on its line before a terminator works, because there it is a statement of its own. Note the shape of the eventual fix is known and cheap once a position exists: a trailing line head labels the position one past the block's last statement, which the pc loop already treats as "this block is done" — for a `For` body that is exactly the continue semantics. **#223:** fall-through before `End If` now works; jumping to terminator labels, including `Cont: Next i`, remains deferred.~~ **FIXED (#2529):** a label or number on a closing or middle line is the end of the block before it, so a `GoTo` to it from inside ends that block, as vb6.exe does (measured, native and p-code). It was not the tree-walking limit: the block catches the jump and finishes, and no position inside a statement is needed. From outside, a `GoTo` goes past an If, Select Case or With and re-enters a Do or While loop at its test; one to a For loop's `Next` is refused, as vb6.exe hangs on it natively. A head on `End Sub`, `End Function` or `End Property` returns, since #2561.
- *Deferred:* **Attribute statement in a procedure body** — FIXED (#832): an `Attribute` line inside a procedure, or after a module-level declaration, is metadata and runs as nothing, as VB6 runs it, and the debugger treats it as a blank line: a step never stops on one, at any nesting, and Set Next Statement onto one is refused. Measured on vb6.exe for VB_UserMemId, VB_Description, VB_ProcData, VB_HelpID, VB_MemberFlags, VB_VarDescription, VB_VarHelpID and VB_VarMemberFlags. Honouring VB_UserMemId (a default member) is a separate question, and for a class HexIDE parsed it is collection, not a wall: #174.
- *Deferred:* **Call-site ByRef keyword** — the call-site `ByRef` keyword throw is a proleap-grammar artifact (not legal VB6). ByRef semantics themselves are fully implemented via slot aliasing. ~~ParamArray unimplemented~~ **FIXED (#2462):** a ParamArray binds each of its arguments ByRef, as vb6.exe measured.
- *Deferred:* ~~**Like operator** (`s Like "a*b"`) — unconditional throw (ExpressionExecutor.cs:872); VB6 pattern match under Option Compare. Deferred at the interpreter deferral list above.~~ **FIXED (#1547):** `VbLike` matches as vb6.exe does over about 190 measured rows, under the module's Option Compare. Under Text it does not take a ligature or sharp s for its letters (#1479).
- *Deferred:* ~~**Variant arithmetic does not promote on overflow**~~ — **FIXED 2026-09-02 (#122)**, oracle-pinned. A Variant has no ceiling and widens Integer -> Long -> Double; a declared type is a ceiling and overflows to Err 6. Driven by operand PROVENANCE, not by the result: a literal counts as fixed, and a Variant on either side lifts the ceiling. `Vb6Value.HasFixedType` carries it, because fixedness propagates through sub-expressions (`(a + 0) * 3` still overflows for a declared `a`) and an operand may be a call result with no slot to interrogate — the shape of `Fact = n * Fact(n - 1)`, which this was filed from. The issue's original table had `30000 * 3` widening; it raises Err 6, and building to that row would have promoted `Dim i As Integer : i = i + 1` past 32767 in silence.
- *Deferred:* ~~**Variant vs declared, for division by zero**~~ — **FIXED (#234)**: measured over every core type, Boolean, Empty, String and mixed operands, native, p-code and the IDE alike, zero over zero is Overflow (6) and anything else over zero is Division by zero (11), whatever the operands' provenance; a Decimal operand makes both 11. `VbNumeric.cs` does exactly that. The Variant-versus-declared split this entry waited on is not what vb6.exe does.
- *Deferred:* ~~**No implicit variable declaration; `Option Explicit` collected but never enforced**~~ — **FIXED
  2026-09-02 (#171)**, oracle-pinned. `x = 5` on an undeclared name raised Err 424, so HexIDE behaved as
  though `Option Explicit` were permanently on — while `PrePass` recorded `RequireVariableDefinitions` and
  nothing read it. Both halves were backwards. An undeclared name is now a procedure-local Variant, Empty,
  fresh per call, created on write and reported as Empty on read; `Option Explicit` rejects it, at runtime
  rather than compile time (a divergence — VB6 refuses to compile, so an undeclared name on a never-executed
  path still fails there).
- *Deferred:* ~~**A `Dim` allocated when its statement executed, not at procedure entry**~~ — **FIXED 2026-09-02**. VB6
  treats `Dim` as a declaration, so the local exists for the whole invocation. Three consequences, all now
  correct: reading a local above its `Dim` gives the declared type's zero rather than resolving to a
  module-level *procedure* of the same name; a `Dim` in an untaken branch still declares (VB6 has no block
  scope); and scope-exit release doesn't depend on what ran
  ([the order is the names'](vb6-fidelity-oracle/the-order-a-procedures-locals-let-go-of-their-objects.md)). Collected by
  `ProcedureInfo.DeclaredLocals` — a list of declaration sites, no relationship between them, which is the
  pre-pass boundary in `CLAUDE.md`. Measured: ten locals per call cost **zero** recursion depth, so eager
  allocation needs no lazy scheme.
- *Deferred, reclassified from Walled:* ~~**Enum members with non-literal values**~~ — **FIXED (#207)**: `PrePass.VisitEnumerationStmt` folds each
  member's constant expression (`&H`, `&O`, arithmetic, earlier members) in a single forward walk, as vb6.exe
  evaluates it.
- *Deferred, reclassified from Walled:* ~~**Private `Type`/`Enum` module scoping**~~ — **FIXED (#208)**: `BasicInterpreter.TryResolveType` applies the
  procedure rule to Types (the declaring module's own first, then other modules' Public ones, two foreign
  Publics "Ambiguous name detected"), and the pre-pass keeps Private Enums apart.
  [#8021](https://github.com/hexide-io/HexIDE/issues/8021) and #7981 extend that lookup to record fields,
  function and property results, and qualified Enum reads. Each nested Type resolves fields from its own
  declaring module. The issue records the measurements for standard modules, classes and forms.
  HexIDE still runs `Module2.kA` and `Module2.pMax` where the Enum or Const is Private in Module2, and a Function
  `As Module2.Point` where Point is. VB6 refuses each as it compiles (measured).
- *Partial:* ~~**ChDir / ChDrive**~~ — **FIXED 2026-08-03**, oracle-pinned. (Audit nit corrected: they never applied the
  side-effect — the string-unpack always failed — so both *always* threw. Now: ChDir coerces the arg to a path,
  mapping any failure to Path Not Found (76); ChDrive uses the first char as the drive letter — empty = no-op,
  a non-letter → Invalid Procedure Call (5), an unavailable drive → Device Unavailable (68).)
- *Partial:* ~~**Bitwise/logical And/Or/Xor/Not on Long or floating operands**~~ — **FIXED 2026-09-02 (#166)**, oracle-pinned. `TryUnpack<int>` had no Long/Single/Double rung, so any `&H…&` flag mask raised TypeMismatch. Replaced with a measured result-type ladder (`VbBitwise`): each operand reduces to 32 bits on its own terms rather than being coerced to a common type first, floats round half-to-even, and the result reports at the wider width floored at Integer — except that two Bytes stay **Byte** and two Booleans stay **Boolean**. `Not` keeps its operand's own width, so `Not CByte(5)` is **250**, an eight-bit complement, not -6. `Empty` is an Integer zero. Null was deferred because `Null Or 5` returns 5, which no per-bit three-valued rule predicts. The rule is implemented under [#5876](https://github.com/hexide-io/HexIDE/issues/5876). Table in `vb6-fidelity-oracle/bitwise-and--or--xor--not--the-result-type-ladder.md`.
- *Partial:* ~~**Cross-module unqualified access to Public/Global variables & Consts**~~ — **FIXED 2026-10-14 ([#880](https://github.com/hexide-io/HexIDE/issues/880))**, oracle-pinned: each module sees the other standard modules' Public variables and Consts bare, behind its own names, and a name two modules export is "Ambiguous name detected" where it is used. Private ones stay invisible bare. Qualified scalar and array-element stores, object Set stores and array-element reads are also fixed (#1006, #965), using runtime module lookup; the issue measurements pin each form. What it said before: qualified `Module1.x` works; unqualified cross-module *variable* reads throw `VBVariableNotDefinedException` (the fallback resolves only cross-module Public procedures/intrinsics, not other modules' variable envs; each env isolated at BasicInterpreter.cs:227). VB6: Public standard-module vars are project-global. **Over-claimed** — interpreter-advanced Phase 1 + ROADMAP:166-168 record this precedence chain COMPLETE, but only procedures were implemented.
- *Partial:* ~~**An omitted positional argument is dropped**~~ — **fixed (#135, 2026-09-01)**. `MsgBox "x", , "T"` used to lose the blank and shift everything after it one place left, so the title bound to Buttons; proven with `MsgBox "hello", , vbCritical`, which set the *icon*. Never a MsgBox defect — the argument list is built generically, so any call using VB6's blank-argument form mis-bound, silently. Cause: the grammar's `argCall` is optional, so a blank produced **no parse node**, and `context.argCall()` returned only what was written. Argument slots are now rebuilt from the separators (slots = commas + 1) and a blank holds `Vb6Value.Missing` — its own type, not `Empty`, so the binder can tell "not supplied" from "supplied as Empty" and an `Optional` parameter still takes its declared default.
  - ~~**`IsMissing` is still not implemented**~~ — **implemented (2026-09-01)**, on top of `Vb6Value.Missing`. An `Optional` Variant without a default that the caller left out (or left blank mid-list) starts out Missing, including explicit `As Variant` (**#866**). A default supplies its value; `As Integer` supplies zero. The original claim about every declared type overgeneralised that Integer measurement. An omitted argument now reports as VB6 does: `TypeName` `"Error"`, `VarType` 10 (`vbError`), `IsEmpty`/`IsNull` False, `IsError` **True**. Oracle-pinned; see *IsMissing, and the shape of an omitted argument* in [`vb6-fidelity-oracle/ismissing-and-the-shape-of-an-omitted-argument.md`](vb6-fidelity-oracle/ismissing-and-the-shape-of-an-omitted-argument.md).
    - **`CVErr` implemented (#2520):** a separate Error subtype holds 0–65535; `IsError` covers it and Missing. The [issue’s native/p-code measurements](https://github.com/hexide-io/HexIDE/issues/2520) pin its construction, explicit CStr/CInt/CLng/CDbl conversions, predicates, equality, and implicit-use error 13. Missing remains a separate binding sentinel with its existing measured 448 conversions. The [#2613 follow-up measurements](https://github.com/hexide-io/HexIDE/pull/2613) add ordered comparisons, CBool/CByte/CSng/CCur, CDec/CDate error 13, Select Case error/resumption, and Print/Write/Debug.Print/MsgBox display. CVDate and declared scalar stores raise 13 ([#7827 measurements](https://github.com/hexide-io/HexIDE/pull/7811)). Error-Variant record I/O and Input # remain unimplemented.
    - **Forwarding Missing ([#8186](https://github.com/hexide-io/HexIDE/issues/8186)):** a supplied Missing Variant reaches Variant parameters intact. Declared scalar stores raise 13 for both Missing and CVErr(5) and preserve the previous value, including array elements, Type fields, function results and ByRef stores ([Missing](vb6-fidelity-oracle/an-argument-left-out-is-an-error-value.md#what-raises-13), [CVErr](vb6-fidelity-oracle/cverr-and-the-error-subtype.md)). Declare, RaiseEvent and control methods were unmeasured in this slice. Expression uses such as concatenation still differ and are tracked in [#7995](https://github.com/hexide-io/HexIDE/issues/7995).
- *Deferred, reclassified from Walled:* ~~**Multi-level qualified member access**~~ — **FIXED (#173)**. Reads fold
  through `ResolveMemberChain` (since 2026-09-02); module-qualified UDT field stores reach the owning module, array
  elements and another module's Public UDT included, and a chained `Set` stores the final object reference. A field
  store through a UDT-returning property or function writes only the returned copy, calls the getter once, and never
  calls its Let, as [measured](vb6-fidelity-oracle/chained-writes-qualified-set-and-udt-returning-members.md) natively
  and as p-code. `Set` through a class-typed UDT field is supported by #3924, including module-qualified chains. Object, Collection and project-class array fields allocate and take element `Set` since [#4596](https://github.com/hexide-io/HexIDE/issues/4596), with independent array copies sharing object references and measured Erase/scope-exit release timing; StdFont, TextBox and Control array fields now allocate and enforce the measured Set constraints ([#4925](https://github.com/hexide-io/HexIDE/issues/4925)); StdFont, TextBox, Control, Form and StdPicture scalar fields now take Set and Nothing with the measured type checks, and held TextBox/StdFont fields accept Let through their defaults. Indexed record receivers, object/Variant array fields and plain Variant fields take Set; Integer, variable-length String, nested-Type and Integer-array-element targets raise "Object required" ([#3924 measurements](https://github.com/hexide-io/HexIDE/issues/3924), native and p-code, 2026-11-20). Other recognised scalar object field types, including ADODB.Connection and project-form names, and Set with successive index groups, indexed object defaults, As New scalar fields, other scalar targets (including fixed-length Strings), non-Integer scalar array elements or typed scalar arrays held in Variant fields remain explicitly refused pending measurements (#3924).
