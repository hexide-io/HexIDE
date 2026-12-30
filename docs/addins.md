# Add-ins

## Using add-ins

An add-in adds tools, menus and settings to HexIDE. HexIDE comes with one already installed, its own [AI Chat](ai-chat.md).
Others you get from the people who make them: HexIDE has no list of add-ins to choose from yet.

**To install one,** open **Add-Ins → Add-In Manager…**, which is the Add-Ins page in Options. It shows the folder for the
add-ins you install: `addins`, beside your settings. Extract the add-in into a folder of its own in there, so that its `addin.json` is
directly in that folder, and start HexIDE again. Updating HexIDE leaves that folder alone.

**HexIDE still looks in the program's own `addins` folder too,** where its own add-ins are, and where you installed yours up to 0.12.
If an add-in is in both, the newer version runs, so an update in your folder is enough. At the same version the one in the program's folder
runs, and HexIDE's own always do. To choose the other one, press **Deactivate** on the page of the one that runs, which switches off both, and
then **Activate** on the other's page.

**On a Mac, move your add-ins out of the application before you update from 0.12 or older.** They're in
`HexIDE.app/Contents/Resources/addins`, and replacing the application removes them. HexIDE doesn't ask again about a moved add-in that you
had allowed, and one that you had deactivated stays so. Leave HexIDE's own where they are: the new version brings them, and HexIDE asks about one
that lies in your folder.

If your `addins` folder is a link to another computer, HexIDE doesn't read it.

**HexIDE asks before an add-in runs for the first time.** The question names the add-in and who signed it. An add-in runs
with full access to your computer: it can read and change your files, use the network and start other programs. So press
**Allow** only for one you trust, and **Block** to keep it from running. **Trust details…** shows the signatures: compare the
publisher's fingerprint with the one on the publisher's own website. [TRUST.md](../TRUST.md) says more. HexIDE
doesn't ask about the add-ins it comes with.

**HexIDE doesn't load an add-in without a valid signature,** which is what proves who made it and that nobody has changed it since.
Nothing appears when that happens. The add-in's page under Options → Add-Ins has the reason.

**While an add-in is installed, AI Chat included, HexIDE asks hexide.io** at each start, and about every hour, whether any has been withdrawn.
[TRUST.md](../TRUST.md) says what is sent.

**An update is installed the same way,** by replacing the files in the add-in's folder while HexIDE is closed. HexIDE asks
again, because it's a different build from the one you allowed.

**Each add-in has a page of its own** under Options → Add-Ins, with its version, publisher and status:

- **Deactivate** takes its menus, commands, windows and language servers away at once, and it stays off at the next start.
  **Activate** turns it on again.
- **Revoke consent** makes HexIDE forget your answer and ask again at the next start. It's also the way back if you pressed
  **Block** and have changed your mind.

**To remove one,** close HexIDE and delete the add-in's folder. One in the program's folder may need an administrator.

## The host API

This part is for people who write add-ins.

An add-in receives `IHexIdeHost` in `Initialize`. Use that host for IDE capabilities; keep it for work
that happens after initialization. The [addin-system spec](../openspec/specs/addin-system/spec.md)
describes the contribution, editor, project, diagnostic and lifecycle surfaces. The interface and its XML
documentation are in [IHexIdeHost.cs](../IDE/HexIDE.Core/Addins/IHexIdeHost.cs).

### Where a window opens

`host.ToolWindows.Register` opens your window at the right, in the column of the other tool windows. An editor or a designer needs more room, so say that
it belongs among the documents:

```csharp
window = host.ToolWindows.Register("designer", new AddinTitle("Form Designer"), null, () => new DesignerView(), ToolWindowPlace.Documents);
```

- **Registering puts its tab behind the one in front,** so it covers nobody's code when HexIDE starts. Call `window.Show()` when there's something to
  see. That brings it to the front, as opening a code window does, and gives it the keyboard: your content gets it if it's `Focusable`.
- **For several files at once,** register a window for each, with an id of its own, and `Dispose` its handle when the file is closed. Register it again
  when the file is opened: it's back where it was.
- **Whoever docks it elsewhere finds it there** at the next start, and Reset Window Layout puts it among the documents again. A window that floats is
  back where it was docked before ([#9216](https://github.com/hexide-io/HexIDE/issues/9216)). If people had the window at the right before your
  add-in asked, HexIDE moves it once.
- **It needs HexIDE 0.13.0.** Pack your add-in with `--min-hexide-version 0.13.0`. An older HexIDE then says that it's too old for the add-in, which
  would otherwise fail at that call.

### Reporting a failure after loading

HexIDE catches what your commands, menu items, checks, event handlers and project templates throw, and reports it for
you on your add-in's page in Options → Add-ins. That includes an `async` handler, after its `await`. It can't catch what
your own windows and controls throw while Avalonia is drawing them or passing them input, nor what you post to the UI
thread yourself: an exception there still ends HexIDE, so catch those yourself.

Call `host.ReportFailure(message, exception)` when a loaded add-in encounters a failure the user should
see. The exception is optional. For example, report a language-server registration failure from a later
project-open callback:

```csharp
try
{
    connection = host.RegisterLanguageServer(server);
}
catch (Exception exception)
{
    host.ReportFailure("The project's language server could not be registered.", exception);
}
```

HexIDE logs the complete message at Warning with the exception and the add-in's manifest title and id.
Options → Add-ins shows the latest report below that add-in's status, with the time and up to 500 message
characters (followed by an ellipsis when shortened). The add-in supplies the message; HexIDE localizes
the surrounding label. The status stays unchanged: reporting does not unload the add-in.

Only the latest report is retained, including the exception's type and message and the report time.
It stays in memory until the next start; disabling and enabling do not clear it. Reopen Options to read
a report made while the page was open. Calls from unknown or removed add-ins are logged and otherwise
ignored. The interface's empty default implementation keeps existing host implementations compatible.
