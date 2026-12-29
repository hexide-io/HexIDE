# Attaching a language server

A language server is a separate program that reads your code and supplies the editor's help: the lists of names as you type, and
the red lines under mistakes. **For VB6 you need nothing from this page,** because HexIDE comes with a server for it. Read on to
get the same help for another kind of file, or to use a VB6 server of your own.

Servers are
configuration, not code: you add one in **Tools → Language Servers…**, which opens the Language & Debug Servers window, or
by writing a file. The bundled VB6 server is an ordinary entry in
that file's defaults rather than a special case beside it — so you can replace it, or switch it off.

## Adding one, in short

You need the server itself first. Install it as its own website says, and note the command that starts it and what has to follow
the command. The example is [rumdl](https://github.com/rvben/rumdl), a server for Markdown files, which starts with `rumdl server`.

1. Open **Tools → Language Servers…** and press **Add**.
2. Fill in these boxes, and leave the others empty. Choose the `transport` before the last two, which appear once you have.
   `extensions` and `arguments` are marked JSON, so they need the quotes and brackets shown here:

   | Box | For example |
   |---|---|
   | `id` | `markdown` |
   | `extensions` | `[".md"]` |
   | `languageId` | `markdown` |
   | `transport` | `stdio`, unless the server's website says otherwise |
   | `command` | `C:/tools/rumdl.exe` |
   | `arguments` | `"server"` |

3. Press **Save**, then **Test** beside the new entry. A server that works gives "The server initialized." and usually its name,
   such as "Reported by the server: rumdl 0.2.79". Otherwise it says where it stopped.
4. **Close HexIDE and start it again.** Until then, files of that type open without the server, and the window's **Restart** button
   doesn't change that.

**If a file gets no help from its server,** look at the status bar. When the server couldn't start, it says so beside the caret's
position, for as long as you're in a file the server is for. Click there: the same window opens at the server's own box, which says
how far the server got, why it stopped, and what it printed. A mistake in `lsp-servers.json`, the file your entries are kept in, is
listed at the top of the window, under *Configuration problems*. If HexIDE can't read the file at all, none of your entries show
until it's mended, and the status bar says nothing.

**To remove a server,** delete its entry from that file, which is described next: everything from its `{` to its `}`.

## Where the file lives

```text
%AppData%/HexIDE/lsp-servers.json          Windows
$XDG_CONFIG_HOME/HexIDE/lsp-servers.json   Linux and macOS, when XDG_CONFIG_HOME is set
~/.config/HexIDE/lsp-servers.json          Linux and macOS otherwise
```

When HexIDE is started with [`--user-data-dir`](command-line.md), the file is read from that directory
instead, which is the way to try a server without changing the configuration you work in.

It does not exist until you create it or save an entry in the window. **Deleting it restores the defaults**, and
removes every server you added, which is the intended way
to undo an experiment that went wrong: the bundled server is compiled in, so no edit to this file can
leave you without VB6 support permanently.

**The bundled server comes from the Basic provider**, `hexide.basic`, which registers it as HexIDE starts
([#6215](https://github.com/hexide-io/HexIDE/issues/6215)). An entry for `hexide.vb6` that writes only some fields
is applied to the provider's server each time it registers, just as it would be over any default, and the file's
`arguments` for it are added then too. While no provider has registered it, as when HexIDE starts with
`--no-provider`, Language & Debug Servers says your entry for `hexide.vb6` is waiting for `hexide.basic`. A complete
entry replaces the provider's server, and the provider's isn't added.

Connection changes take effect on IDE restart. Server-owned `settings` apply as soon as an entry is
saved in Language & Debug Servers, without restarting the server. An edit made to the file outside
HexIDE applies at the next start, or when an entry is next saved in that window.

Each server row offers **Restart**, including a stopped or failed server. It stops that entry if
necessary, starts it with the registration loaded when HexIDE started, and sends it the open documents
it claims. Other entries keep running. The protocol inspector records that you requested the restart.
Restart does not reload `lsp-servers.json`; connection edits still take effect when HexIDE next starts.

## Editing in the window

Tools → Language Servers… offers **Add** and **Edit** for user entries, and **Customize** for
bundled entries. The same form covers the entry fields below, including capture limits, workspace-file
and project-import declarations. Field names use the JSON spelling so they match this reference.
Fields marked JSON accept JSON values (including `null`); other fields accept plain text. Clearing a
populated value writes `null`. When customizing, untouched fields inherit their defaults, while clearing
a populated field writes an explicit `null` override. A new field left blank stays absent.
Existing entry ids are read-only.

Opening the form focuses its first field. Only the fields scroll; validation problems, the command
preview and Save stay below them while you edit. Cancel or Save returns to the server list.

Validation uses the same loader and configuration-problem messages as the file. Invalid JSON names
the field using its form label, followed by 1-based line and character column (`field:line:column`).
Transport, connection roles and trace use dropdowns with the documented choices and an empty choice
for an unset value (inherited when left untouched during Customize). An existing unrecognized value
remains selected and is reported as a problem. Only the selected transport’s fields are shown; hiding
a field preserves its value. The form shows the full
command with arguments and environment, resolving pipe placeholders against the current project. Without
a project folder, workspace placeholders stay visible with an explanation. Nothing starts from the form.
**Save** is consent to the displayed command and remembers its command identity, including arguments and
environment. Connection changes take effect on IDE restart; `settings` changes apply on Save.

A bundled entry is read-only. Customize writes only the fields changed from its defaults, plus its id;
normal layering rules still apply. Saving patches only changed values: other entries, unknown fields,
and comments remain as written, including unknown fields inside the nested declarations. If the file
changes while the form is open, saving refuses to overwrite it and asks you to reopen the form.
New entries put each property on its own line, using the surrounding indentation, with `id` first
and the remaining fields in the order below. New properties added to existing entries also use their
own lines and documentation order. New entries use inline arrays when neighboring entries do.
Cancel writes nothing. The window does not refresh by itself after a hand edit yet.

## Testing an entry

Press **Test** beside a bundled or user definition to check its current resolved entry without opening
a document. A command the IDE has not seen, or whose arguments or environment have changed, is shown
in full for confirmation first. **Run** agrees; Cancel, Escape and closing the dialog run nothing.
Disabled entries can be tested too; the result explains that normal starts remain disabled.

While the trial runs, its button reads **Testing…** and is disabled. The result stays beneath the row:
reported identity, advertised and declined capabilities, or the startup steps and where they stopped.
A connected server that never answers initialize is called out explicitly, as is a server needing an
open project. The stop outcome is included. When the test started or reached a server, **Show its
messages** opens the trial's separate `test:<id>` protocol capture.

Nothing the server asks to do in the editor is allowed during a test: it cannot open documents,
apply edits or ask editor questions, and it is never registered for documents. A declared workspace
file is not written; a failure may therefore mean the server needs that file from a real start,
which generates it with consent.

## A worked example

```jsonc
{
  "version": 1,
  "servers": [
    {
      "id": "markdown",
      "displayName": "Markdown language server",
      "extensions": [".md", ".markdown"],
      "languageId": "markdown",
      "transport": "stdio",
      "command": "C:/tools/some-markdown-server.exe",
      "arguments": "server"
    }
  ]
}
```

Comments and trailing commas are allowed — this is a file you edit by hand, not a wire format.

For Windows paths, write forward slashes first: `C:/tools/new/server.exe`. Doubled backslashes
(`C:\\tools\\new\\server.exe`) also work. Single backslashes are JSON escapes: an invalid escape
rejects the file with repair guidance and the field and position. A valid escape such as `\t` or `\n`
silently means a tab or newline instead of a backslash and a letter.

HexIDE warns about these control characters in `command`, `arguments`, `workingDirectory`, and
`workspaceArtifact.path`, including every array `arguments` element and every `environment` value,
naming the field (with the array index or environment variable) and showing the likely intended backslash
path. This warning does not rewrite the value or reject the entry; other validation still applies.
`cwd` is not a configuration field HexIDE supports.

JSON errors in Tools → Language Servers name the file, a 1-based line and character column,
and the JSON path. Non-ASCII text before the fault counts as characters, rather than UTF-8 bytes
([#3065](https://github.com/hexide-io/HexIDE/issues/3065)). The log keeps the report in English.

## The fields

| Field | Required | Meaning |
|---|---|---|
| `id` | yes | Identifies the entry. Reusing a default's id with a complete entry replaces that default wholesale, keeping its position and inheriting nothing. Only an entry that omits required fields adjusts the default: unwritten fields inherit; explicit `null` clears a field. Objects and arrays replace the whole field, rather than merging their contents (#1209). |
| `extensions` | yes | The file extensions this server **serves**. A document must match one of these; a language label can further narrow routing. |
| `languageId` | yes | What this server wants those files **called**, in the protocol sense. It also narrows routing for explicitly labelled archive sources, and `vb6` lets a `.cls` claim take the project's class modules; see below. |
| `transport` | yes | `stdio`, `pipe`, `websocket` or `tcp`. A pipe entry without `command` owns only its connection; closing it leaves the server running. |
| `command` | for `stdio` | The executable to launch: a path, or the name of a program on `PATH`. See [Which program a command names](#which-program-a-command-names). Optional on `pipe` or `tcp` — see *Starting the server yourself* below. |
| `arguments` | no | Command-line string or array of strings. Part of the command's identity — see *A command you have not run before*. |
| `environment` | no | Map of environment variable names to string values, layered over the inherited environment for a launched stdio or pipe server. |
| `workingDirectory` | no | Empty means the server runs in whichever project is open, which is usually what you want. |
| `pipeName` / `pipeRole` | for `pipe` | `pipeRole` is `connect` (default) or `listen`, ignoring case and surrounding whitespace. An unrecognised value produces a warning and falls back to `connect`. On Linux and macOS, an absolute `pipeName` is used verbatim as a Unix domain socket path; a bare name becomes `/tmp/CoreFxPipe_<name>`. |
| `endpoint` | for `websocket` or `tcp` | e.g. `ws://localhost:1234/` or `tcp://localhost:6005`. A server on this computer is reached directly when a proxy is set. |
| `tcpRole` | for `tcp` | `connect` (default) or `listen`; other values reject the entry. |
| `websocketRole` | for `websocket` | `connect` (default) dials the server; `listen` waits for the server to dial HexIDE. |
| `displayName` | no | Shown wherever servers are listed. Defaults to the id. |
| `initializationOptions` | no | Server-specific JSON passed unchanged in the `initialize` request. Omitted or null means the field is absent from the handshake; an empty object is sent as `{}`. |
| `settings` | no | Server-owned JSON object. `workspace/configuration` resolves sections by dotted path; empty or absent sections return the whole object. Missing paths return `null`; `editor.tabSize` always comes from Tab Width. Saving or reloading entries sends changed settings to that server only. |
| `trace` | no | How much this server should say about its own work: `off` (default), `messages` or `verbose`. It travels in the handshake, so it sets what the server *starts* at; changing it on a running server is a separate thing the IDE does for you. Misspell it and the server still starts, with tracing off and a warning. |
| `priority` | no | Breaks ties for features that cannot merge two answers, such as formatting and rename. Higher wins. The bundled server sits *below* the default, so your own server wins without you having to know this field exists. A configuration entry serving VB6 above the bundled entry's priority also takes its claimed extensions from that entry. |
| `enabled` | no | `false` switches an entry off entirely — no process, no registration. Switching off `hexide.vb6` is no longer needed to stop it serving beside a higher-priority configured VB6 server. |
| `capture` | no | How much of this server's conversation the protocol capture may hold. See *Giving one server a bigger record* below. |
| `restartOnProjectChange` | no | `true` restarts this connection when projects join or leave the group, reopening its documents. Off by default; use for servers that ignore workspace-folder notifications. |
| `workspaceArtifact` | no | A workspace-relative `path`, registered `provider` id and provider-owned `settings`. Generation requires consent; see [Generated workspace files](#generated-workspace-files). |
| `chatTools` | no | Whether AI Chat may use tools and context this server offers: `hints` (default) asks before each call unless the tool says it only reads, `ask` asks before every call and takes no context, `off` uses none. See [Tools for AI Chat](#tools-for-ai-chat). A misspelled value asks before every call, with a warning. |

Use the array form when quoting matters: `"arguments": ["host", "server --stdio"]` passes two arguments
exactly as written, including spaces, quotes and empty strings. The legacy string form still uses .NET
command-line parsing. HexIDE launches processes directly, with no shell and no tty; shell expansion and
interactive SSH prompts are unavailable. Pipe placeholders also work within each array element. Both
`arguments` and `environment` may be omitted or null.

**A key in `endpoint` or `arguments` stays out of the log** (#7652). Wherever HexIDE names a WebSocket endpoint, in
its log, in the Language & Debug Servers window, in the protocol capture and in an exported conversation, the user
name, the password and the value of each query or fragment parameter read `<redacted>`. The host, port, path and
parameter names stay. A launched server's arguments are logged at Debug only, and the log is kept at Information
unless `HEXIDE_LOG_LEVEL` says otherwise; at Information it gives the executable and how many arguments it got.
A key carried in the address's path, as in `wss://host/ws/<key>`, can't be told from an ordinary path segment, so it
is shown as written. An `@` after the host makes the rest ambiguous, because it may end a password that holds a `/`, `?`
or `#`. HexIDE then hides everything up to it, the host included, and the whole address if a `?` or `#` comes first
(#7917). A password holding one of those has to be written escaped to work: `%2F`, `%3F` or `%23`.

### Adding arguments to a server without replacing it

The bundled VB6 server's command is something HexIDE finds when it starts: its path differs between a
build from source and an installed copy. An incomplete user entry with the same id can adjust individual fields
without copying that command. To append arguments instead of replacing the arguments field, name the id
in the file's top-level `arguments`:

```jsonc
{
  "version": 1,
  "arguments": {
    "hexide.vb6": ["--some-flag", "value"]
  }
}
```

The arguments are **added** after the entry's own, whichever entry holds that id, a default or one of yours. They
are added in the form the entry's own arguments take: a list joins a list, and a string joins a string with a
space between them. An entry with no arguments takes them as written. The other cases are listed in the server
list's problems, and change nothing:

- an id no server has;
- a server HexIDE connects to but does not start, such as a WebSocket endpoint;
- a list added to a string, or the reverse, which HexIDE would otherwise have to quote or split by guesswork.

Added arguments are part of what the server runs, so the first start after adding them shows the
[new-command notice](#a-command-you-have-not-run-before).

### Extensions serve; the identifier names

These two are easy to confuse and they do different jobs.

A twinBASIC server must claim each source extension and declare `languageId` `twinbasic` to receive a
`.twinproj` or `.twinpack` source entry (`.twin` or a VB6 source extension); other entries route by extension.

**`extensions` claims the documents a server can receive.** **`languageId` decides
what the server is told they are.** Two servers may claim the same extension and disagree about what to call
it — one saying `python`, another `python3` — and both are right; each has its own connection and hears its
own answer. An entry with the right identifier and none of the right extensions is sent nothing.

**HexIDE's own forms, modules and classes route the same way.** Each reaches a server under a name ending in
the extension it is saved with: its file's `file:` URI once it has one, and
`untitled:<Project>/<Name>.frm` (or `.bas`, `.cls`, `.ctl`, `.pag`) until then. Each is sent as the whole
file, header and designer block included. So a VB6 server receives the kinds whose extensions it claims, and
an entry claiming only `.bas` receives standard modules and nothing else. The bundled entry claims `.bas`,
`.cls`, `.frm`, `.ctl`, `.pag`, `.dob` and `.dsr`, and declares `vb6`. How documents are named, and what
happens when a name changes, is in [`lsp-client.md`](./lsp-client.md).

**A configured VB6 server takes its extensions from the bundled server**
([#5384](https://github.com/hexide-io/HexIDE/issues/5384)). For each extension, the bundled `hexide.vb6`
entry stops claiming documents when another configuration entry claims that extension, establishes VB6
(by a VB6 extension other than `.cls`, or `languageId: vb6`), and has a priority greater than the bundled
entry's priority (normally -1000). This applies to members and carried files; the carried `.cls` content
check below still applies. An entry claiming `.bas`, `.cls` and `.frm` leaves the other bundled extensions
alone. Equal or lower priorities keep side-by-side routing, and a LaTeX `.cls` claim displaces nothing.
An add-in's project-owner route takes precedence; its server outside its own project type does not
displace the bundled entry. Overriding `hexide.vb6` itself remains the bundled entry.

**A project's class modules also require a VB6 claim.** A `.cls` is a VB6 class module and
equally a LaTeX class file, so claiming `.cls` is not enough to receive the project's classes; reading it as
a claim on VB6 would hand a LaTeX server your source. The entry must also establish that it serves VB6, by
claiming one of `.bas`, `.frm`, `.ctl`, `.pag`, `.dob` or `.dsr`, or by declaring `languageId: vb6`. That is
a routing constraint, and it never makes a claim on its own: an entry declaring
`vb6` that claims no VB6 extension is still sent nothing. A `.cls` the project merely carries is judged by
its content instead: an entry that serves VB6 receives it only when its first non-blank line is
`VERSION 1.0 CLASS`, so a LaTeX class file the project carries no longer reaches the bundled VB6 server
([#279](https://github.com/hexide-io/HexIDE/issues/279)). Every other entry claiming `.cls` still receives
it by extension. The check is made when the file opens, and editing it does not change where it goes until
it is opened again.

> Earlier revisions of this section said HexIDE's forms and modules had no extension on the wire, and that
> an entry naming the language `vb6` received them whatever extensions it claimed. Both were true while those
> documents were named by a private `vb6://` scheme, and neither has been since
> [#273](https://github.com/hexide-io/HexIDE/issues/273) named them by their files, or by an `untitled:`
> name carrying their extension until they have one. An entry that relied on its identifier alone needs the
> extensions it serves added to `extensions`.

## Giving one server a bigger record

HexIDE keeps a record of every language-server conversation, and the amount it holds is capped so a long
session cannot grow without bound. The caps are deliberately uneven-friendly: server traffic is wildly
uneven, and on an identical editing script one server returned around a hundred times another's bytes,
almost entirely completion replies. So each connection gets its own budget, and you can raise the one that
needs it without paying for it everywhere.

Defaults sit at the top of the file; a `capture` block inside a server entry overrides them for that server
only.

```jsonc
{
  "version": 1,

  // Everything not overridden below.
  "capture": {
    "frameBytes": 131072          // keep more of each large message
  },

  "servers": [
    {
      "id": "clangd",
      "extensions": [".c", ".cpp", ".h"],
      "languageId": "cpp",
      "transport": "stdio",
      "command": "clangd",

      // This one is noisy, and only this one.
      "capture": { "payloadBytesPerConnection": 67108864 }
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `envelopeEntries` | How many messages a connection's timeline remembers. An envelope is method, direction, size and timing — no message content — so this is cheap. |
| `prologueEntries` | Entries at the start of a connection that are never discarded, so a startup failure can still be explained after a long session. |
| `payloadBytesPerConnection` | Message bodies retained for one connection, once you have armed it. |
| `globalPayloadBytes` | The ceiling across every connection together. **Top level only** — written inside a server entry it is ignored, and HexIDE tells you so, because one server's entry must not decide what the others may cost. |
| `frameBytes` | The most of any single message that is kept, as a head and a tail with the true length recorded. |

**A value out of range is corrected, not refused, and you are told.** Type a payload budget of four
gigabytes and you get the ceiling, with a line in the Language & Debug Servers window naming the field and the value used.
Nothing here can stop the IDE starting.

## TCP language servers

Use `"transport": "tcp"` with `"endpoint": "tcp://localhost:6005"` to connect to a running
server. Set `"tcpRole": "listen"` to wait for a server to dial HexIDE instead. Use `localhost`
for the default loopback listener (IPv4), or `127.0.0.1` or `[::1]`. Connect also accepts DNS names.
Port 0 on a listener asks the OS for a free port. Connect requires a nonzero port. Credentials, paths,
queries and fragments are not accepted in a TCP endpoint.

**HexIDE listens on this machine only.** Whatever dials a listener first is taken as the language
server, and a language server can edit your documents, so any other bind address, such as
`tcp://0.0.0.0:6005`, is refused when the file is read, as it is for a WebSocket listener. A server on
another machine is reached with `connect` instead. Even on loopback, any process on this machine can
dial a listener first. HexIDE talks to whichever connects first, and accepts only that one. Before
#5465 a non-loopback bind was accepted with a warning; an entry that used one now shows a
configuration problem and is ignored until its endpoint is changed.

An optional `command` launches the server, as for pipes, with `arguments`, `workingDirectory`
and `environment`. `{host}` and `{port}` in arguments receive the endpoint host and actual bound
port; `{pid}`, `{workspaceUri}` and `{workspaceDir}` work as for pipes. HexIDE binds before
launching in listen mode, so a child can dial immediately, including with port 0. In connect mode,
a launched server is retried during the 30-second connection timeout while it starts listening.
A failed connection names the endpoint. A server HexIDE launches has its stdout, stderr and exit
reported and is stopped on teardown; an external server keeps running when HexIDE disconnects.
Externally owned connections can reconnect; launched servers are one-shot.

```json
{
  "id": "example.tcp",
  "extensions": [".example"],
  "languageId": "example",
  "transport": "tcp",
  "tcpRole": "listen",
  "endpoint": "tcp://localhost:0",
  "command": "example-language-server",
  "arguments": ["--connect", "{host}:{port}"]
}
```

## Letting HexIDE start a pipe server

A `pipe` entry connects to a server that is already running. Give it a `command` and HexIDE will start
that server itself, then connect to it — which makes the entry self-contained, rather than something that
only works if you remembered to launch the server first.

```jsonc
{
  "id": "example",
  "extensions": [".bas"],
  "languageId": "vba",
  "transport": "pipe",
  "pipeName": "hexide.example",
  "command": "C:/tools/example-server.exe",
  "arguments": "--pipe {pipe} --workspace {workspaceUri}",
  "workingDirectory": "C:/tools/example"
}
```

For a server listening on a Unix domain socket on Linux or macOS, use an absolute path:

```jsonc
{
  "id": "example-unix",
  "extensions": [".bas"],
  "languageId": "vba",
  "transport": "pipe",
  "pipeName": "/tmp/hexide-example.sock",
  "command": "/usr/local/bin/example-server",
  "arguments": "--pipe {pipe}"
}
```

### Placeholders in `arguments`

| Placeholder | Becomes |
|---|---|
| `{pipe}` | The pipe name. |
| `{pid}` | The HexIDE process ID, in decimal. |
| `{workspaceUri}` | The open project as a `file:` URI — the same one sent as `rootUri`. |
| `{workspaceDir}` | The same directory as a plain path. |

**`{pipe}` is the one you will always need**: a server that has to be told which pipe to create cannot be
given a fixed command line.

**The workspace pair is for a server that takes the workspace as an argument** rather than reading it from
the handshake. Without them such an entry could only name one absolute path, so it would serve one project
on one machine — and a `.vbg` group or a second checkout would silently point the server at the wrong tree.

`{workspaceUri}` is spelled by the same code that spells `rootUri`, so the two cannot disagree. That
matters more than it sounds: a server told one directory on its command line and a different one at
initialize does not fail — it loads one workspace and answers questions about the other.

**With no project open, or a project not yet saved and no folder chosen, an entry using either workspace
placeholder waits without launching.** The Language & Debug Servers window keeps it `NotStarted` and shows why.
A later document open retries it; the first project save supplies the root and starts it without a reopen. The warning is logged once
per entry. Substituting nothing would hand the server a flag with no value.

`{pid}` lets a server that supports watching its owner exit when HexIDE crashes or is forcibly stopped.
On Windows, HexIDE also assigns stdio and launched pipe servers to a kill-on-close job, so assigned
processes and descendants they subsequently launch end with HexIDE even without cooperative PID
watching. A descendant launched before assignment is not covered. On Linux and macOS, each stdio or pipe server
HexIDE launches runs under a guard process, `HexIDE.LspGuard`, which ends the server's process group when
HexIDE exits, cleanly or not (#2147).
Pass it using that server's owner-process argument. It works without an open project. HexIDE still kills
the launched process tree on clean shutdown; passing a PID does not enforce cleanup if the server ignores it.
A launched pipe server gets two seconds to exit before that kill, even during bring-up. Once `initialize`
has answered, HexIDE first attempts `shutdown` (with its own two-second deadline) and `exit`. Before
that reply, neither is sent. A pipe server HexIDE did not launch is left running: teardown closes only
the connection, without `shutdown` or `exit` (#313).

**Each is one argument, whatever the folder is called.** In the string form HexIDE splits your line first and fills it in
afterwards, so quotes around a placeholder are fine and not needed.

**A folder name can stop a server that starts through a shell.** HexIDE refuses to start it, and the reason names the folder:
- **A `.cmd` or `.bat`:** a folder with a `%` in its name. If another argument in the entry holds a double quote, that can also
  refuse a folder with `&`, `|`, `<`, `>` or `^` in its name.
- **`cmd /c` as the command:** a folder with any of `&`, `|`, `<`, `>`, `^` or `%` in its name.
- **`sh -c`, `bash -c`, PowerShell and the like:** a folder with anything but letters, digits, spaces and common path
  punctuation in its name. A script's own arguments aren't checked: `bash server.sh {workspaceDir}`, or
  `powershell -File server.ps1 {workspaceDir}`.

To avoid all of them, name the server's own program as the `command`, or its `.cmd` rather than `cmd /c`.

### Which program a command names

A `command` is a path, or the name of a program. HexIDE looks for a name beside itself, then on Windows in the system
folders, then on `PATH`. It doesn't look in the project's folder, and it skips any folder on `PATH` that isn't a full path. A path
that isn't a full one, such as `bin/server`, is taken from HexIDE's own folder.

On Windows, HexIDE also sets `NoDefaultCurrentDirectoryInExePath` for a server, so a `.cmd` doesn't look in the current folder for
the programs it runs. To take that out, set it to an empty string in the entry's `environment`.

### `workingDirectory` is a different question

It says where the server **runs**; the placeholders say which workspace it should **analyse**. They are
easy to conflate and often differ: a server with a required install layout has to be launched from its own
directory, while the code it must read is wherever your project is. HexIDE keeps them separate, so setting
`workingDirectory` never changes what `{workspaceUri}` expands to.

Leave `workingDirectory` out and the server runs in the open project's directory, the same as `stdio`. Set
it when the server needs to be somewhere specific — some servers resolve their own configuration relative
to where they were started, and that is part of whether they work at all.

**An unsaved project has no workspace root until a folder is chosen.** Servers that need no workspace
argument can start, inheriting HexIDE's working directory. Once you save, running servers are restarted
at the saved project's directory the next time a document is opened; a save that gives a document its first
file is such an open. Servers waiting for a workspace argument can start then too. If a chosen project
directory does not exist, HexIDE also inherits its own working directory without creating the folder;
the chosen workspace root is still sent to the server.

A `workingDirectory` **you** set is never second-guessed this way. If it does not exist the server does not
start, and the reason names the directory — because you meant that directory, and quietly running somewhere
else would give you a server confidently answering about the wrong tree.

**A launched server is not reconnected to.** When HexIDE owns the process, a server that dies stays dead
for the session: retrying the same pipe would mean waiting for something nobody is going to start. A pipe
entry with no `command` behaves as it always has, and is re-dialled, because its lifetime is someone
else's business.

It also changes who is announcing what — see below.

## A command you have not run before

The first time HexIDE is asked to launch a particular command line, it says so rather than launching it
quietly. Typing a path into your own configuration is consent; a file appearing with a path in it is not,
and this file is an ordinary file any process running as you may write. An entry is launched on every
start thereafter, so without this, writing that file would be a durable way to have the IDE run something
indefinitely and silently.

The **arguments are part of the command's identity**, not just the executable: `node` is harmless, and
`node /tmp/something.js` is whatever that script says.
So is the `environment`: `NODE_OPTIONS`, `LD_PRELOAD` or `PATH` change what the same command line runs,
so adding or changing a variable is announced too. Reordering them is not, and an entry with none keeps
the identity it had before.

This applies to a `pipe` entry that carries a `command` exactly as it does to a `stdio` one. What
decides it is whether HexIDE starts a process, not which transport the entry names — a pipe it merely
connects to is someone else's decision to have run something, and announcing that would be reporting
a fact about a program the IDE did not start.

Nothing is refused — refusing to run what you typed into your own file would be theatre. The launch is
simply not silent.

### An address you have not connected to before

An entry that only connects starts nothing, but it still reaches something: HexIDE sends the server your
project's folder in `initialize`, which is a path under your user profile, and then the text of each open
document it claims. A `tcp` or `websocket` entry with role `connect` can name another machine. So the
address it dials is part of its identity too, and the first time an entry dials an address, or after the
address changes, it is announced the same way, as *will connect to an address HexIDE has not connected to
before*. An entry that launches a command and then connects is announced once if either changes.

A pipe isn't counted: HexIDE only dials a pipe on this machine. Until #5465, an entry that only connected
was never announced, so after upgrading, each such entry is announced once, and so is a `tcp` entry that
has both a command and a `connect` endpoint.

Testing an entry from the Language & Debug Servers window asks before it starts or dials anything new, and records
it when you agree.

## Tools for AI Chat

[Setting up AI Chat](ai-chat.md) says how to give it a key and a service.

A server can offer AI Chat tools and a context fragment (#4257). The assistant sees them beside AI Chat's own
tools, named `lsp1_…`, `lsp2_…` and so on, with a description that names the server. A server offers them by
declaring `experimental.hexide.chatTools` in its capabilities; [the client document](lsp-client.md#tools-for-ai-chat)
has the wire shape.

- **Only servers HexIDE runs for you count:** HexIDE's own, one in this file, or one an add-in you allowed
  contributed. Each request goes only to the server that offered the tool, and only while it runs.
- **A call asks first** unless the tool says it only reads (`readOnlyHint: true` and `destructiveHint: false`)
  and doesn't say it runs code. `"chatTools": "ask"` makes every call ask and takes no context from the server;
  `"off"` uses nothing from it.
- **What is sent:** what those tools return, and the context fragment, go to the AI service AI Chat is set up
  for, as AI Chat's privacy notice says. The context, and results of tools that say they only read, go without
  asking.
- **Limits:** 32 tools per server, a description of 1,024 characters, an input schema of 8 KB, a result of
  16 KB and a context fragment of 8 KB. A tool name is letters, digits, `_`, `-`, `.` and `/`, up to 64
  characters; a tool with any other name is left out, and the log says so.

**Your choice in Tools → Options → AI Chat Tools wins** over a server's `chatTools`, for an add-in's server too,
whose entry the add-in writes: *On* (ask unless the tool only reads), *Ask before every call*, *Off*, or *As
configured*, which follows the entry. It can't turn on a server whose route can't offer tools at all.

Only HexIDE's own add-ins, AI Chat among them, can use these tools. Another add-in sees none, because the
add-in that uses them is the one that shows the question.

## Servers start when they are needed

Nothing starts at launch. A server starts when the first document with an extension it claims is opened, so
a project containing no Markdown never pays for a Markdown server, and a broken server for a language you
are not using cannot spoil startup for you.

## When a server seems to do nothing

In order of likelihood:

1. **Check the log** — Help → Open HexIDE Log Folder opens the build’s log folder (the name follows its
   brand). IDE logs are in `ide/`, and bundled language-server logs are in `lsp/`. For the stock build,
   the IDE logs are under `%LocalAppData%/HexIDE/logs/ide/`. A malformed entry is reported there with the
   reason, the field, and the line and column. A rejected entry does not stop the others from working.
   In-process `System.Diagnostics.Trace` output, including an add-in’s own failure reports, reaches
   this log too (#5071): critical, error and warning events at Warning, other events and plain text
   at Debug (enable with `HEXIDE_LOG_LEVEL=Debug`). Warning events carry the writer’s assembly as
   `TraceSource` where the stack identifies it.
2. **Use forward slashes for Windows paths**, or double each backslash in JSON. An invalid escape
   names the offending field, such as `$.servers[0].command`, with the line and position and the two
   supported forms. Valid escapes can instead produce control characters: the loader warns about those
   in path fields and shows the likely intended path, leaving the legal value unchanged.
3. **Have you opened a file it claims?** Servers start lazily, so a server for a language you have not
   opened is *expected* to be absent.
   **Or is it waiting for the project's code-trust answer?** A server that isn't HexIDE's own waits while the
   project holds code from outside this computer, or names a member HexIDE didn't open, and its row says so. Answer
   the question HexIDE asks, or allow the project's code to run. A Restart doesn't start it. An entry that reuses
   the bundled server's id with a command of its own waits too, as any other server does. See
   [untrusted-code.md](untrusted-code.md).
4. **Does it defer its analysis to save?** HexIDE tells a server about a save only if the server asked to
   be told, which it does through its own capabilities. Nothing to configure — but it explains a server
   that seems to answer nothing until you save.
5. **Check `extensions`.** Routing requires an extension claim; a twinBASIC archive source also requires
   `languageId` `twinbasic`. An entry with the right identifier and the wrong extensions serves nothing.
6. **A VB6 server claims `.cls` and is sent none of the project's class modules?** A `.cls` claim alone
   does not take them. Claim another VB6 extension it serves, or declare `vb6`; see *Extensions serve; the
   identifier names*.

## Configuration problem language

Tools → Language Servers translates configuration-problem prose into the active IDE language, updating
when you switch languages (#3031). JSON keys and values, server ids, paths, pointers and locations remain
as written. Field lists use each language's complete heading rather than English singular/plural fragments.
A single unknown field uses a singular heading where the language distinguishes it. Quoted option
values use the same quotation style as the other values in their message. Selectable problem lines wrap
within the tab, including long paths and the final diagnostic location. Underlying exception details remain
verbatim after a translated explanation. Logs retain English messages.

## What is deliberately not here

- **Per-project configuration.** Attaching a server is a decision about what code runs on your machine,
  and a per-project file is written by whoever wrote the project.
- **Discovery of servers already installed.** Nothing scans your machine for language servers.

For an incoming WebSocket, set `"websocketRole": "listen"` and an endpoint with a trailing slash
(e.g. `ws://localhost:1234/lsp/`). HexIDE owns that HTTP listener until teardown and accepts one
WebSocket connection per establishment attempt, with a ten-second timeout. A reconnect listens again.
Listening uses the platform HTTP listener: Windows may require a URL reservation for the configured
HTTP prefix, and `wss` requires an HTTPS certificate binding. Failure to bind, upgrade or accept is reported
as a connection failure.

**HexIDE listens on this machine only.** Whatever dials in is taken as the language server, and a language
server can edit the document, so the endpoint must be `localhost`, `127.0.0.1` or `[::1]`; any other host is
refused before anything is bound, and a server on another machine is reached with `connect` instead. A dial
from another address is refused, and so is one carrying an `Origin` header: a browser sends one on every
WebSocket handshake and a language server sends none, and a WebSocket is outside the browser's same-origin
policy, so without that check any page open in a browser could dial the IDE first. A refused dial is logged,
and the IDE goes on listening for the real server. There is still no authentication: another program on this
machine can dial in.

### Generated workspace files

A server entry can request a file with `workspaceArtifact` (#455):

```json
"workspaceArtifact": {
  "path": "compile_commands.json",
  "provider": "clangd",
  "settings": { "arguments": ["clang", "-DHEXIDE_PROBE"] }
}
```

The `clangd` provider creates one compilation-database entry for each carried `.c`, `.cc`, `.cpp`
or `.cxx` source or `.h`, `.hh`, `.hpp` or `.hxx` header. `settings.arguments` is the compiler
command and its arguments; the filename is appended as a separate argument, and the command runs in that file's directory. The default is
`["clang"]`. This is a core provider seam, not yet a public add-in contract (#457).

The `rdcore` provider writes the `.rdproj` that RDCore's language server reads from the workspace root,
without which it analyses nothing. Use it together with project import to seed a missing file before
startup ([below](#rdcore)), or alone for a build that cannot import:

```json
"workspaceArtifact": { "path": ".rdproj", "provider": "rdcore", "restartOnChange": true }
```

It lists every form, module, class and user control the project carries by its path relative to the
workspace root, including one in a subfolder or beside the project's folder, and carries the project's
references and its Conditional Compilation Arguments. It lists no other files, because RDCore parses
anything listed as code. For a project saved as a `.vbp`, it records that file as `SourceProject`, relative
to the workspace root and separated by `/`, as RDCore's import does ([below](#rdcore)).
`settings.version` sets the file's `Version`, which names the file's format. The default is `1.0`, the format
RDCore reads and writes, and RDCore opens a file of any version from `6c1ed90d` on. An older build refuses a version newer than its own, so set `settings.version` to `0.1.0` for one. A `.rdproj` you wrote yourself
is left alone. For a build that reads the file only when it starts, the entry should also set
`"restartOnChange": true`: then a module added while it runs is analysed after a restart, rather than from its
next start.

`restartOnChange` restarts the server when a regeneration changes the file's bytes, for a server that reads its
artefact only when it starts (#2072). It is off unless set, and a server that watches its own artefact, as clangd
does its compilation database, should leave it off. The write before the first launch, an identical regeneration,
and a refused or denied write don't count; taking the file back when there is nothing to describe does. The
debounce that batches regeneration batches restarts too, so several quick project changes give one restart. Only
that server is restarted, its open documents are opened on it again, and the restart is recorded on its
connection in **Tools → Protocol Inspector**. It is a stopgap until such a server re-reads the file itself.

Before launch, HexIDE asks: “Server X has requested to write local file Y.” **Allow** permits that
server in that workspace for this session; **Allow Always** remembers that server/workspace pair.
Either covers only that file and provider: if the entry later names a different `path` or
`provider`, HexIDE asks again.
**Deny** starts the server without generating the file and records the reason in the log and on its
connection in **Tools → Protocol Inspector**. Persistent
grants are listed under **Tools → Options → Workspace files**, where **Reset** makes the next session
ask again. Permission for one workspace never permits writes in another.

Only workspace-relative paths resolving inside the workspace, including through links, are accepted.
An existing file is left alone without prompting unless its bytes still match HexIDE's last recorded
write. This protects compilation databases produced by CMake and files edited by hand. Unchanged
content is not rewritten; changed content replaces the owned file atomically. When the project gives a
provider nothing to describe, such as clangd with no C or C++ files, HexIDE neither asks nor writes,
and removes a file it wrote that nobody has changed since. A directory, an empty file or anything
larger than 8 MB at the artefact's path is never treated as HexIDE's, and is left alone unread.
Refused paths, provider failures, failed writes and files left alone are also explained on the
connection in the inspector.

**Known limit:** HexIDE checks the path again after you answer the prompt, then writes. A process
writing into the workspace at that same moment could swap a parent folder for a link between the
check and the write, and the write would follow it. Nothing in .NET closes that gap; it needs
something already able to change the project's files.

Forms, modules, carried files and reference changes trigger debounced regeneration. Completed writes
and removals notify connections with matching `workspace/didChangeWatchedFiles` registrations (#456);
clangd watches its own compilation database. No file is
generated without a declaration, and core contains no backend schema.

### Project-import declarations

`projectImport` (#2363) is recognised as an object with a non-empty `command` and an `arguments` JSON
array. For example:

```json
"projectImport": {
  "command": "example.importProject",
  "arguments": [{ "uri": "{uri}", "text": "{text}", "overwrite": true }]
}
```

The template model replaces string values equal to `{uri}` or `{text}`, including in nested objects
and arrays. Other values and property names remain literal; `overwrite` above is a JSON boolean,
not a placeholder. Inserted text is JSON-escaped and is never substituted a second time.

After initialization, HexIDE calls the declared command for the first loaded project in each folder, using its saved `.vbp`
URI and the current in-memory project serialization. Membership, reference and modeled project-setting
changes repeat the import after the same 300 ms debounce used for generated workspace files. The command
must also appear in the server's advertised `executeCommandProvider.commands`. A declared import replaces
that entry's ongoing `workspaceArtifact` generation. When both fields are declared and the file is
missing, HexIDE asks for artefact-write consent and seeds it before launch. It never overwrites an existing file,
or asks about one,
or records ownership of the seed. Later project changes only import.

Reply `notes` appear in the server output. Failed imports, unavailable commands and projects without a
saved path appear as configuration problems in Tools → Language Servers; the server remains available.
After a successful import, open documents are pulled for diagnostics without previous result IDs, until
that connection receives `workspace/diagnostic/refresh`; subsequent refreshes are then the server's job.
Automatic transport reconnect re-imports only on the next project change; immediate imports currently
cover registry startup and workspace-root replacement. Workspace-folder changes are sent before the import on
the same debounce (#2364). Importing does not make HexIDE an artefact writer, so an entry that declares
`projectImport` also receives the file-operation notifications its server asks for (#2248), whether or not it
also declares `workspaceArtifact` (#2915).

If two loaded projects share a folder, an entry declaring `workspaceArtifact` or `projectImport`
reports a configuration problem in Tools → Language Servers naming both projects and the folder.
Only the first project in load order is written or imported for that folder; the second never
replaces it. The problem clears on the project-change debounce when the folders no longer collide.
This also applies to RDCore, which uses one `.rdproj` per folder (#261).

#### RDCore

RDCore's language server takes its project this way. The entry it needs today runs it over a named pipe and
imports the project with `rdcore.importProject`:

```json
{
  "id": "rdcore-vba",
  "displayName": "RD-VBA (RDCore)",
  "extensions": [".bas", ".cls", ".frm"],
  "languageId": "vba",
  "transport": "pipe",
  "pipeName": "RDCore.HexIDE",
  "pipeRole": "connect",
  "command": "path/to/RDCore.LanguageServer.exe",
  "arguments": "--pipe-name {pipe} --workspace {workspaceUri} --platform-root path/to/rdcore",
  "priority": 10,
  "restartOnProjectChange": true,
  "workspaceArtifact": { "path": ".rdproj", "provider": "rdcore" },
  "projectImport": {
    "command": "rdcore.importProject",
    "arguments": [{ "uri": "{uri}", "text": "{text}", "overwrite": true }]
  }
}
```

`restartOnProjectChange` is enabled here because RDCore advertised folder-change notifications but did
not load a folder added after startup in the [#261 measurement](https://github.com/hexide-io/HexIDE/issues/261)
(main `90334dd6`, 2026-11-14). HexIDE keeps one connection for the group and restarts it after the project-change
debounce when membership changes. This setting is separate from `workspaceArtifact.restartOnChange`,
which responds to changed generated file bytes; adding an outside source folder alone does not trigger it.
Membership here uses the workspace's project snapshots: a project without a chosen folder gives a server no
folder to load, so it counts from when its folder is chosen.

Give `command` the absolute path of your build.
`--platform-root` takes the absolute path of the unpacked RDCore folder that contains `rdcore.json` and
the `RDCore.LanguageServer` folder. If neither the option nor `RDCORE_PLATFORM_ROOT` is set, RDCore's
language server stops at once with "The platform root is not given", and HexIDE reports that the process exited.
The import needs a saved project: an unsaved one is reported
in Tools → Language Servers rather than given an invented URI. If your build doesn't advertise
`rdcore.importProject`, the same window reports the command as unavailable: use the
[`rdcore` workspace-artefact provider](#generated-workspace-files) in place of `projectImport`.

RDCore's language server needs .NET 11 from RDCore `d6496d6fb` on
([#4058](https://github.com/hexide-io/HexIDE/issues/4058)). If .NET 11 is installed somewhere other than
its default location, add `"environment": { "DOTNET_ROOT": "<that folder>" }` to the entry. RDCore starts
its own helper processes, which find .NET through `DOTNET_ROOT` or the default location, never through
PATH. Put it on the entry rather than on HexIDE's own environment: a `DOTNET_ROOT` without the runtime
HexIDE itself needs stops HexIDE from starting, with .NET's "install .NET" message.

For servers contributed by an add-in, settings live in the user's settings and can be reset on the
add-in's Options page; see [contributed server settings](lsp-client.md#contributed-server-settings).

**Server settings.** Put the server's settings section inside `settings` (#4255). RDCore asks for the
`rdcore` section, so this turns off its block-end inlay hints (`[Main]` after `End Sub`) and keeps the
others:

```json
"settings": { "rdcore": { "InlayHints": { "BlockEnds": false } } }
```

That shape was measured against RDCore `3cab50ab`, whose other hint kinds under `InlayHints` are
`Arguments`, `NextVariables`, `ImplicitModifiers` and `ImplicitTypes`. The setting names are RDCore's,
so check them against the RDCore build in use.

The Language & Debug Servers entry editor accepts this object as raw JSON. Saving an edit sends
`workspace/didChangeConfiguration` with the new object to this server only, and RDCore then asks for its
section again. Connection fields still require an IDE restart.

HexIDE writes RDCore's `.rdproj` before RDCore starts, only when the folder has none and artefact
consent is granted; the import then rewrites it as RDCore's own file. This is a first-open bridge until
RDCore reads the language again after an import ([#3317](https://github.com/hexide-io/HexIDE/issues/3317)),
and is to be removed then.

**A VB6 project.** With this entry, a `.vbp` project needs no `initializationOptions` language:
the `rdcore` provider records its `SourceProject` before startup, so RDCore can load VB6's implicit
`VBRUN` and `VB` libraries on first open. A language the entry names in `initializationOptions` still wins.
