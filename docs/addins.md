# Add-ins

## Using add-ins

An add-in adds tools, menus and settings to HexIDE. HexIDE comes with one already installed, its own [AI Chat](ai-chat.md).
Others you get from the people who make them: HexIDE has no list of add-ins to choose from yet.

**To install one,** open **Add-Ins → Add-In Manager…**, which is the Add-Ins page in Options. It shows the folder add-ins
live in: `addins`, beside the program. Extract the add-in into a folder of its own in there, so that its `addin.json` is
directly in that folder, and start HexIDE again. If you
installed HexIDE with the Windows installer, that folder is under Program Files, so Windows asks for an administrator.

**On a Mac,** that folder is inside `HexIDE.app`. Replacing the application with a newer one removes the add-ins you've
installed, so keep their archives ([#8605](https://github.com/hexide-io/HexIDE/issues/8605)).

**HexIDE asks before an add-in runs for the first time.** The question names the add-in and who signed it. An add-in runs
with full access to your computer: it can read and change your files, use the network and start other programs. So press
**Allow** only for one you trust, and **Block** to keep it from running. **Trust details…** shows the signatures: compare the
publisher's fingerprint with the one on the publisher's own website. [TRUST.md](../TRUST.md) says more. HexIDE
doesn't ask about its own add-ins.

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

**To remove one,** close HexIDE and delete the add-in's folder.

## The host API

This part is for people who write add-ins.

An add-in receives `IHexIdeHost` in `Initialize`. Use that host for IDE capabilities; keep it for work
that happens after initialization. The [addin-system spec](../openspec/specs/addin-system/spec.md)
describes the contribution, editor, project, diagnostic and lifecycle surfaces. The interface and its XML
documentation are in [IHexIdeHost.cs](../IDE/HexIDE.Core/Addins/IHexIdeHost.cs).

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
