# Setting up AI Chat

AI Chat is an assistant panel that comes with HexIDE as an add-in: **Tools → AI Chat**. HexIDE has no AI service of
its own. AI Chat talks to the one you choose, with your own key, or to a model running on your own computer. This page is
for HexIDE 0.12.0 and later.

## What you need

One of these two:

- **A key for a service on the internet.** A key is a long password that lets a program use the service in your name. You make one
  on the service's own website: for [Anthropic](https://platform.claude.com/settings/keys), the service AI Chat starts with, or for
  [OpenAI](https://platform.openai.com/api-keys). The service charges for what a program uses, apart from any subscription you may
  have to its own chat.
- **A model on your own computer,** which needs no key. Another program runs it, such as
  [Ollama](https://ollama.com/). Then skip to [Choose the service](#choose-the-service).

## Give it a key

**An environment variable is the better way,** because the key then isn't in a file. Set it before HexIDE starts:

| Variable | Used for |
|---|---|
| `HEXIDE_AI_API_KEY` | whichever service you've chosen. It comes first |
| `ANTHROPIC_API_KEY` | `https://api.anthropic.com` only, which is the service AI Chat starts with |
| `OPENAI_API_KEY` | `https://api.openai.com` only |

One that applies wins over a key in the file. For example, with an Anthropic key:

- **Windows:** in a Command Prompt, type `setx ANTHROPIC_API_KEY "your key"`. Then start HexIDE again.
- **Linux:** in a terminal, type `export ANTHROPIC_API_KEY="your key"`, and start HexIDE from that same terminal.
- **Mac:** a program opened from Finder or the Dock doesn't see what you set in a terminal, so the file below is easier.

**Or put the key in `chat-settings.json`,** a file you make yourself, in the folder that
[`lsp-servers.json`](language-servers.md#where-the-file-lives) is in:

```text
%AppData%/HexIDE/chat-settings.json          Windows
$XDG_CONFIG_HOME/HexIDE/chat-settings.json   Linux and macOS, when XDG_CONFIG_HOME is set
~/.config/HexIDE/chat-settings.json          Linux and macOS otherwise
```

With [`--user-data-dir`](command-line.md), it's in that directory instead. The key is stored there as plain text:

```json
{
  "apiKey": "your key"
}
```

**To see that it works,** open **Tools → AI Chat**, type a question and press **Send**. AI Chat first tells you what it will send
and where: press **Send** there too. If a reply comes, you're done.

## Choose the service

`chat-settings.json` also says which service to use. Every line is optional, and these are the defaults:

```json
{
  "apiKey": "",
  "baseUrl": "https://api.anthropic.com/v1",
  "modelId": "claude-opus-5-5"
}
```

- **Another service:** set its `baseUrl` and `modelId`. Any address but Anthropic's has to speak the OpenAI chat
  protocol: its website will say "OpenAI-compatible". AI Chat adds `/chat/completions` to the address itself. For OpenAI:

  ```json
  {
    "baseUrl": "https://api.openai.com/v1",
    "modelId": "a name from OpenAI's list of models"
  }
  ```

- **A model on your own computer** needs no key. This is the address Ollama uses, and `ollama list` shows its models' names:

  ```json
  {
    "baseUrl": "http://localhost:11434/v1",
    "modelId": "the model's name"
  }
  ```

- **`http://` works only for your own computer.** Any other address has to be `https://`, or AI Chat refuses to send.

**The file is read each time you send,** so a change counts from your next message.

**A mistake in the file stops the message, and AI Chat says which line to look at.** So does a setting it doesn't know, such
as `baseurl` for `baseUrl`. A name that starts with `$`, such as `$schema`, is ignored.

### When a message isn't answered

AI Chat shows the number the service sent back and the reason it gave, and puts your message back in the box. A key, an address, or
your name in a file's path reads `<redacted>` there. A computer's name that stands by itself can't be told from any
other word, so read the reason once before you show it to somebody else.

| What AI Chat says | What to look at |
|---|---|
| error (401) or (403) | your key |
| error (404) | `baseUrl`, which ends in `/v1` for most services, and `modelId` |
| error (429) | how much you've used, or how fast |
| Nothing answered on this computer | whether the model is running, and the port in `baseUrl` |
| There's no computer with the name in `baseUrl` | the name, or your connection |
| The service has moved | the new address goes in `baseUrl`. AI Chat doesn't follow it by itself |

### The other settings

| Setting | Default | What it does |
|---|---|---|
| `maxTurnsBeforeCompaction` | `20` | When the conversation reaches this many messages, AI Chat asks the service to summarise the older ones, and sends the summary in their place |
| `maxTokens` | `64000` | The longest reply to ask for. Anthropic only |
| `thinking`, `effort` | not set | Passed on as written, as `thinking` and `output_config.effort`. Anthropic only |
| `workspaceId` | not set | The workspace to use. Anthropic only |

## What is sent, and when

**Nothing goes to a service that isn't on your computer until you agree.** Before your first message to one, AI Chat says
what will be sent and where, with the buttons **Send** and **Cancel**. Cancel sends nothing. It asks again for a different service.

After that, the active file's contents and the errors HexIDE shows for it (its diagnostics) go with your messages. For a form, the contents include its
layout and captions. The assistant can also read any other file in your loaded projects, list a project's files, and
read diagnostics, without asking.

**The assistant asks before it changes a file, runs the project or stops it.** So does **Apply**, which puts a code block
from a reply in place of everything in the file it names. A language server can offer tools of its
own, and [Tools for AI Chat](language-servers.md#tools-for-ai-chat) says which of those ask.

**The conversation is kept** in `chat-history.json`, in the same folder as the settings. **New** starts another one, and moves the
old one to a file of its own beside it. AI Chat doesn't read those old files again, so you can delete them.
