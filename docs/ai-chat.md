# Setting up AI Chat

AI Chat is an assistant panel that comes with HexIDE as an add-in: **Tools → AI Chat**. HexIDE has no AI service of
its own. AI Chat talks to the one you choose, with your own key, or to a model running on your own computer. This page is
for HexIDE 0.12.0 and later.

## Give it a key

**An environment variable is the better way,** because the key then isn't in a file. Set it before HexIDE starts:

| Variable | Used for |
|---|---|
| `HEXIDE_AI_API_KEY` | whichever service you've chosen. It comes first |
| `ANTHROPIC_API_KEY` | `https://api.anthropic.com` only, which is the service AI Chat starts with |
| `OPENAI_API_KEY` | `https://api.openai.com` only |

One that applies wins over a key in the file.

**Or put the key in `chat-settings.json`,** a file you make yourself, in the folder that
[`lsp-servers.json`](language-servers.md#where-the-file-lives) is in:

```text
%AppData%/HexIDE/chat-settings.json          Windows
$XDG_CONFIG_HOME/HexIDE/chat-settings.json   Linux and macOS, when XDG_CONFIG_HOME is set
~/.config/HexIDE/chat-settings.json          Linux and macOS otherwise
```

With [`--user-data-dir`](command-line.md), it's in that directory instead. The key is stored there as plain text.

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
  protocol. AI Chat adds `/chat/completions` to the address itself.
- **A model on your own computer** needs no key:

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

**If the service has moved,** AI Chat shows the redirect as an error and doesn't follow it. Put the new address in `baseUrl`.

### The other settings

| Setting | Default | What it does |
|---|---|---|
| `maxTurnsBeforeCompaction` | `20` | When the conversation reaches this many messages, AI Chat asks the service to summarise the older ones, and sends the summary in their place |
| `maxTokens` | `64000` | The longest reply to ask for. Anthropic only |
| `thinking`, `effort` | not set | Passed on as written, as `thinking` and `output_config.effort`. Anthropic only |
| `workspaceId` | not set | The workspace to use. Anthropic only |

## What is sent, and when

**Nothing goes to a service that isn't on your computer until you agree.** Before your first message to one, AI Chat says
what will be sent and where, and waits for **Send**. It asks again for a different service.

After that, the active file's contents and its diagnostics go with your messages. For a form, the contents include its
layout and captions. The assistant can also read any other file in your loaded projects, list a project's files, and
read diagnostics, without asking.

**The assistant asks before it changes a file, runs the project or stops it.** So does **Apply**, which puts a code block
from a reply in place of everything in the file it names. A language server can offer tools of its
own, and [Tools for AI Chat](language-servers.md#tools-for-ai-chat) says which of those ask.

**The conversation is kept** in `chat-history.json`, in the same folder as the settings.
