# A revocation list that can't be pinned, and says when it is overdue (#311, #315, #5320)

## Why

An add-in runs in HexIDE's process with full trust, so signing and revoking is the only control there is. Four open
questions about the signed revocation list depend on each other, so they are designed together here:

- **[#311](https://github.com/hexide-io/HexIDE/issues/311):** the list can't say how long it may be relied on, nothing
  reads its `schema`, and it gives no reason for an entry.
- **[#315](https://github.com/hexide-io/HexIDE/issues/315) item 6:** nothing can revoke the root.
- **#315 item 7:** the newest list wins, so whoever holds the root can sign one dated years ahead that revokes nothing.
  Every install would keep it until that date.
- **[#5320](https://github.com/hexide-io/HexIDE/issues/5320):** every list needs the offline root, so revoking a stolen
  publisher key waits for a ceremony.

The timing matters. [#4109](https://github.com/hexide-io/HexIDE/issues/4109) replaces HexIDE's root, and the first
release with the new root is the oldest build that any later list has to work for. A build can't be taught a rule after it
ships.

## What changes

Built first, because it needs no change to the list and nothing can add it to a build that has shipped:

- **A list dated in the future is refused.** One issued more than a day ahead of the clock isn't used, and the check counts
  as failed. This closes #315 item 7.

Built next, in any order:

- **A list may say when its successor is due,** in a new optional `nextUpdateUtc`. Once that passes, Options says the list
  is overdue. Its revocations still apply, and add-ins still load.

Designed here, and built as changes of their own (see "Decisions"):

- **A stop for the root itself** (#315 item 6).
- **A supplement signed by an everyday key** (#5320). It can only add to what the root revoked.

Decided against here, with the reasons in [design.md](design.md):

- refusing a list for its `schema` number (#311 item 2);
- reasons that change what HexIDE does with a revoked add-in (part of #311 item 3).

## What this asks of the list signed for the swap

Nothing. It is signed in today's format, and no ceremony step changes.

## Decisions

All three are Jen's, on the Team Desk on 2026-12-22, after the supervisor accepted this design. None of them touches the swap.

1. **The root stop** (`q-root-stop-1222`): build it, and sign one in advance, the next time the signing computer is out for
   something else.
2. **The everyday key** (`q-everyday-revocation-key-1222`): build the supplement, and keep its key in GitHub.
3. **An overdue list** (`q-overdue-revocations-1222`): HexIDE only says so. There is no setting that stops add-ins loading.

## Impact

- **Code:** `RevocationStore`, `RevocationList.Read` and the packer's `sign-revocations`. The second slice adds one Options
  string in every shipped pack.
- **Specs:** `addin-trust`, by the delta here. The root stop and the supplement have no delta here: each gets its own change.
- **Depends on** #315's first part, which makes HexIDE take a list wholly or not at all.
