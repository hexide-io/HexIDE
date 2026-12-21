# A language server not HexIDE's own waits for a project's code-trust answer (#7484, #6907)

## Why

A language server reads a project's files itself, with the developer's rights, and follows the paths those files name.
A project from outside this computer can name paths on other computers, and a member its load refused for naming one
(#5920) is exactly such a path. HexIDE never reads it, but until this change any server the developer had attached was
told about the project as soon as it opened: started for it, given its folders, and sent its documents.

[#6907](https://github.com/hexide-io/HexIDE/issues/6907) asked that a server wait on the same answer that running the
code waits on. [#7484](https://github.com/hexide-io/HexIDE/issues/7484) found the refused members were not recorded
anywhere a later step could read, so nothing could wait on them. The rule built here is also the one a provider's
prepare-on-open step calls (#6448), which the maintainer settled on the Team Desk as `q-6448`, answer A.

## What changes

- A project's load records the members it refused, and a group's load the projects it refused.
- **A project is held** while any file of its code from outside this computer hasn't been allowed, or while it names a
  refused member. A language server not HexIDE's own is neither started for a held project nor told about it: no
  document, folder, watched file, working directory, artefact project or pre-launch step.
- **HexIDE's own server is the located binary with its own arguments**, not the bundled id. A configuration entry
  that reuses the id with a command of its own is someone else's server and waits like the rest. HexIDE's own server
  goes on serving the project: it resolves a project file's items by their text and opens none of the paths they
  name (`VbProjectArguments`), it doesn't read a linked `.vbp` (#6120), and its folders are judged (#6906).
- **One question, asked as a held document opens**, naming the servers, the project and what holds it. Its answers are
  kept apart from running the code's: a Yes tells servers about the project and never lets the code run, while a Yes
  to running the code clears the server question too. A No holds for the session.
- **A downloaded project can be asked twice**: about its language servers as it opens, and about running its code at
  F5. The two answers grant different things, so neither stands in for the other except as above.

## Out of scope

- Remembering either answer past the session.
- A server an add-in starts outside the registry; add-in trust is `addin-trust`'s boundary.
