# HexIDE — Explicitly Out of Scope

VB6 features listed here will **not** be implemented in HexIDE. This is a deliberate design boundary, not a backlog. If a feature isn't listed here it is either implemented, in progress, or tracked as missing in [MISSING_FEATURES.md](MISSING_FEATURES.md).

> **Note on COM features:** Some VB6 features depend on the Windows COM/OLE infrastructure. These are *not* out of scope — they remain in active use by VB6 developers — but the unbuilt COM/OLE features will be platform-gated (`OperatingSystem.IsWindows()` only) once implemented. They are tracked in the Windows-only section of [MISSING_FEATURES.md](MISSING_FEATURES.md), not here.

---

## Project types

| VB6 feature | Reason |
|---|---|
| **DHTML Application** | Browser-hosted VB script layer on top of IE4 DHTML. Obsolete technology — Internet Explorer is dead and there is no cross-platform or modern-browser path. |
| **IIS Application (WebClass)** | Server-side web framework tied to IIS COM interop. A dead technology replaced by ASP.NET. |
| **ActiveX Document (.dob / User Document)** | ActiveX Documents hosted inside Internet Explorer or Office binders. No value in 2026; both host environments are effectively defunct. |

## IDE designers and project items

| VB6 feature | Reason |
|---|---|
| **More ActiveX Designers** | Proprietary third-party designer plug-ins loaded via COM. The plug-in mechanism requires Win32 subclassing that is incompatible with Avalonia's rendering model, making this unworkable even on Windows. The correct long-term path is a managed extensibility API. |

## IDE integrations and tooling

| VB6 feature | Reason |
|---|---|
| **SDI mode** | The single-document interface mode was rarely used and adds significant layout complexity for negligible value. |
| **Source Safe integration** | Visual SourceSafe is a dead product and will never be supported. (Version control in general is no longer delegated wholesale to external tools — staged first-class **Git** integration is planned for the Modern shell.) |
| **COM add-in hosting** | The popular VB6 add-ins rely on deep Win32 subclassing that is incompatible with Avalonia's rendering model — this is blocked by architecture, not just COM, and would not work even on Windows. A managed extensibility API is the correct long-term path. |
| **Package and Deployment Wizard** | Produces MSI/CAB installers using VB6's native runtime DLLs. Incompatible with the HexIDE interpreter model. Projects requiring a deployable EXE use *File → Make With → VB6 compiler* (runs an installed VB6.EXE). |
| **Data Environment Designer** | Enterprise add-on (`MSDATED.DLL`) that was niche even in 1998 and is unused today. Its VB6 menu items (*Save Selection*, *Save Change Script*, *Delete Table from Database*, *Select All Columns*) are not in HexIDE's menus. |
| **Visual Data Manager** | VB6-era database browser backed by DAO/ADO. Enterprise tooling that saw minimal adoption and has been replaced by modern database tooling outside the IDE. |
| **Visual Component Manager** | Enterprise add-on for storing reusable ActiveX components in a COM-registered repository. Essentially unused since VB6's commercial peak; no value in 2026. |

## Execution model

| VB6 feature | Reason |
|---|---|
| **Native compilation** (*Make {project}.exe*) | HexIDE runs VB6 code in its own interpreter (`HexIDE.Runtime`). Native compile produces a VB6-runtime-dependent Win32 binary; this is only available via *File → Make With → VB6 compiler* (runs an installed VB6.EXE). No separate native compiler is planned. |

## Platforms

| Platform | Reason |
|---|---|
| **Android** | Not supported. Projects deleted. |
| **iOS** | Not supported. Projects deleted. |
| **Browser / WASM** | Moved to out of scope. The add-in system requires `Assembly.Load` at runtime, which is incompatible with AOT publication — and AOT is a hard prerequisite for a viable WASM build. Removing AOT also removes the only viable WASM path. The WebSocket-hosted LSP idea is separately deferred (it remains interesting but no longer drives any current design work). |
| **32-bit Windows** | Not supported, decided in [#692](https://github.com/hexide-io/HexIDE/issues/692). HexIDE ships `win-x64` and `win-arm64` builds, and the README's support rule covers 64-bit desktop operating systems only. Windows 11 has no 32-bit edition. |
| **A 32-bit (`win-x86`) build of the IDE** | Not planned ([#692](https://github.com/hexide-io/HexIDE/issues/692)). What needs a 32-bit process is the running program, not the editor: `Declare` code that passes 32-bit addresses, and in-process 32-bit COM servers. So programs are to run in a separate runner process at the project's bitness, x86 under WoW64, while the IDE stays 64-bit ([#6805](https://github.com/hexide-io/HexIDE/issues/6805); see MISSING_FEATURES.md's Windows-only section). One IDE process would also force one bitness on every project, and VBA7 chooses it per project. Avalonia supports x86 only at its lowest tier, which #6805 records. |

---

## UI surface items

VB6's own menu items and toolbar buttons that belong to out-of-scope features. HexIDE's menus and toolbars leave them out, except for the managed Add-In Manager noted below. Each entry cross-references the feature-level rationale in the sections above.

### File Menu

| Item | Reason |
|---|---|
| **Save Selection** | Belongs to the Data Environment Designer. |
| **Save Change Script** | Belongs to the Data Environment Designer. |

### Edit Menu

| Item | Reason |
|---|---|
| **Delete Table from Database** | Belongs to the Data Environment Designer. |
| **Select All Columns** | Belongs to the Data Environment Designer. |

### Project Menu

| Item | Reason |
|---|---|
| **Add User Document** | User Document project items are out of scope; see Project types above. |
| **More ActiveX Designers…** | Proprietary third-party COM designer plug-ins; see IDE designers and project items above. |

### View Menu

| Item | Reason |
|---|---|
| **Visual Component Manager** | Enterprise add-on; see IDE integrations and tooling above. |

### Tools Menu

| Item | Reason |
|---|---|
| **Publish** (submenu) | Publishes ActiveX controls and DHTML Applications to web pages. Both underlying project types are out of scope. |

### Add-Ins Menu

| Item | Reason |
|---|---|
| **Visual Data Manager…** | Enterprise database browser; see IDE integrations and tooling above. |
| **Add-In Manager…** | COM add-in hosting is out of scope; see IDE integrations and tooling above. The *managed* Add-In Manager (Phase 44 and later) is in scope — Add-Ins → Add-In Manager… opens Tools → Options at Add-Ins, including when no add-ins are installed. |

### Standard Toolbar

| Item | Reason |
|---|---|
| **Visual Component Manager** | Enterprise add-on; see IDE integrations and tooling above. |

### Toolbox

| Item | Reason |
|---|---|
| **Data** | The intrinsic DAO data control (`VB.Data`). It works through two layers HexIDE does not have. DAO and the database engine behind it open the database and build the recordset the control names. Binding then writes the current record into every control bound to it through `DataSource` and `DataField`, and keeps those controls current as the record moves. Supporting it would mean hosting or reproducing a database engine and adding a binding layer to every bindable control, and an approximation would show wrong records rather than refuse. The IDE’s own ends of that stack are already excluded (Data Environment Designer, Visual Data Manager). Code that calls DAO directly is COM automation, tracked in [MISSING_FEATURES.md](MISSING_FEATURES.md#windows-only-iswindows-gated), not here. The ADO Data Control (MSADODC.OCX) is an ActiveX control and falls under ActiveX hosting. |

For what happens when a form holds a Data control, see the Standard control set row under [Interpreter / Runtime](MISSING_FEATURES.md#interpreter--runtime): like any unmodelled control, it is kept for save, shown as an inert designer box, and refused at F5.
