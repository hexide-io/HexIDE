# A tool's schema, once loaded in a session, stays stale after `/mcp`, in subagents too (measured 2026-10-12)

**Symptom.** A rebuild changed two descriptions and added a tool, and the user ran `/mcp`:

```
ToolSearch {"query":"select:mcp__hexide__get_debug_state,mcp__hexide__get_window_state,mcp__hexide__zz_probe_added"}
→ get_debug_state:   the OLD description   (this session had loaded it before the rebuild)
→ get_window_state:  the NEW description   (this session had never loaded it)
→ zz_probe_added:    present               (added in the rebuild)
```

A fresh subagent then asked `ToolSearch` for `get_debug_state` and got the old description too, so the cache
belongs to the Claude Code session rather than to one conversation. The running DLL held the new text, and
`zz_probe_added` answered, so the server was the new build. Claude Code 2.1.296.

**Found by** another session, which saw the same after a compaction: `add_file` and `set_file_content` read as
they are on `main` while the running build was a branch that extends both descriptions, and the tools' replies
were the branch's. That session had loaded both schemas before its compaction.

**Why it matters.** What a session believes about a tool is how it calls it. A description edited for a
first-time caller cannot be judged in the session that edited it, and a changed signature produces calls
built from the old one. That is how the 2026-09-20 entry (archived) failed: a tool gained a parameter, and the
first call after the rebuild failed against the stale schema.

**Workaround.** Check a changed tool in a new session, or headlessly. Do not rely on `/mcp` or a subagent to
refresh it. A tool the session has not loaded yet is safe to load after `/mcp`.

**Measured again on 2026-12-17, with `notifications/tools/list_changed`.**
- **Claude Code 2.1.351, a minimal stdio server:**
  - the client re-listed within 2 ms and received the new schema;
  - the conversation that had loaded the tool kept the old schema, and its model called the tool without the newly
    required argument;
  - a subagent started afterwards got the new schema. That is reported upstream on
    [anthropics/claude-code#97369](https://github.com/anthropics/claude-code/issues/97369).
- **Claude Code 2.1.346, this IDE's HTTP server**, with a probe build sending the notification on a call's response (#7324):
  - the session listed a tool the rebuild added;
  - a changed description stayed as first loaded, in the conversation and in a subagent started afterwards.
- **Claude Code 2.1.346 again on 2026-12-18, this IDE's HTTP server with main's own notification (#7324)**, three
  runs: the session found and called a tool the rebuild added, and a changed description stayed as first loaded, in
  the conversation and in a subagent started afterwards.
- **The two runs of 2026-12-17 differ** in version and transport, as well as in what the subagent saw. Which of those decides was
  not measured. Neither refreshed the loaded conversation, so the workaround stands.

**Suggested fix.** The client's: drop cached schemas for a server when it reconnects, or when its `tools/list`
changes. Nothing on the server side can reach a schema the client already holds.
[#815](https://github.com/hexide-io/HexIDE/issues/815).
Its issue, #815, is closed, and no HexIDE issue is open for what remains, which is the client's (#645).
