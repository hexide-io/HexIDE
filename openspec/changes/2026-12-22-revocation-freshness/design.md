# Design: revocation freshness, the root, and an everyday key

Everything here extends one signed file, `https://hexide.io/revocations.json`, and its `.sig`.

## 1. Which builds a later list has to work for

| Build | Root it trusts | What it does with a list signed by the new root |
|---|---|---|
| 0.11.0 (measured) and earlier (from reading) | the alpha root | Refuses it, whatever its format. It keeps the list it had, so what was revoked stays revoked, but it learns of nothing new. Options says the check failed. |
| The first release with the new root (planned 0.12.0, 2026-12-28) | v1 | Reads it. Skips fields it doesn't know. With #315's first part, refuses a list it can't read in full, and keeps the one it has. |

So once the swap ships, no change to the list's format can reach 0.11.0, for good or ill. Jen accepted that on 2026-12-07
(`q-4109-revocation-transition`): those builds stop receiving revocations, and the release notes say to upgrade.

**The first v1 build is the floor.** Every list signed under v1 has to be safe for it. If the swap slips a week, the floor
moves to the release that carries it.

**A list only ever grows.** A new kind of information goes in a new field. The three sets every list has had stay present,
and stay lists of plain strings, because the floor refuses anything else and would stop updating.

### `schema` stays unread (#311 item 2)

#311 asked HexIDE to refuse a list whose `schema` it doesn't know, for fear that an older build would read a new shape as
"nothing is revoked". #5315 has since decided the opposite, and `addin-trust` says so: refusing by number would stop every
older install updating the first time the number changed.

#315's first part removes the fear itself. A list in another shape lacks a set it needs, so it is refused whole and the held
list stays. This design keeps #5315's rule. A format that truly can't be extended would need a new address, not a new number.

## 2. A list dated in the future is refused (#315 item 7)

**The attack.** The newest list wins. Whoever holds the root signs one that revokes nothing, dated 2099, and serves it once.
Every install that sees it ignores all later lists.

**`nextUpdateUtc` doesn't stop this,** though #311, #315 and #5320 each expected it to: whoever signs the false list writes
that field too. The bound has to be HexIDE's own.

**The rule.** A fetched list issued more than 24 hours after *now* is refused and logged as an error. The check counts as
failed, and the held list stays. *Now* is the later of the computer's clock and the issue time of the list built into this
release, so a computer whose clock has reset to an old date still accepts lists up to its release's age.

- **What the attacker has left:** lists dated up to a day ahead, each beaten by our next one within that day. They have to
  keep serving theirs, so taking back hexide.io ends it.
- **A clock that is more than a day slow** makes checks fail. Options says so, and nothing already revoked is lost. The
  secure connection to hexide.io usually fails on such a computer anyway.
- **A list already held with a future date** can only come from a computer whose clock was ahead when it fetched one. Its
  revocations keep applying, but it no longer counts as newer than a fetched list whose date is acceptable and no older than
  the bundled list's. Without this, such an install would report a failed check until that date arrived.
- **A clock that reads earlier than the bundled list's issue time is known to be wrong,** so it can't show that a held list
  is dated ahead. The held list then stays the newest. Otherwise a computer whose clock had reset could be given an older
  genuine list, and lose newer revocations (the supervisor's review, 2026-12-22).
- **The limit that leaves:** a clock that is slow, yet later than the bundled list. It makes a genuine held list look dated
  ahead, so an older genuine list, no older than the bundled one, could replace it.
- **The bundled list is never judged by date.** It is part of the build.
- **The packer refuses to sign one** by the same rule, against its own computer's clock.

**This has to be in the first v1 build.** A build without it can be pinned for good by one false list, and no later list can
undo that. It changes no format, so nothing else has to be ready.

**Rejected:** a counter in place of the date (#315 item 2's suggestion). An unreadable date is now refused, and two different
lists with one date are now reported. An attacker could also sign the largest number, which nothing could ever bound.

## 3. A list says when its successor is due (#311 item 1)

An optional top-level `nextUpdateUtc`. A build that doesn't know it skips it.

- **Before it passes:** no change.
- **After it passes, with no newer list:** Options says the list was due to be replaced by that date and hasn't been, and
  the log warns. **Its revocations still apply and add-ins still load.** An overdue list is still the best one HexIDE has.
- **A value that isn't a time, or isn't after `issuedUtc`,** makes the list unreadable, so it is refused whole (#315).
- **What it catches:** someone who keeps serving the list HexIDE already holds. Today that reads as a working check. They
  can hide a new revocation only until the date passes.
- **What it doesn't catch:** anything before that date, or whoever holds the signing key.

**The list signed for the swap leaves it out.** A root-signed list is only replaced at a ceremony, so a date in it promises
a ceremony by then, and missing the promise shows every user a warning. It becomes useful with an everyday key (section 5),
which can sign on a schedule.

**No setting blocks add-ins once the list is overdue** (#311 item 4; Jen, 2026-12-22). A trip offline would switch a person's
add-ins off, and until there is an everyday key, so would every gap between ceremonies.

## 4. A stop for the root (#315 item 6)

Decided: build it, and sign one in advance (Jen, 2026-12-22). It gets a change of its own, so it isn't in this one's delta.

**What it's for.** If the root's key is stolen, packages signed with it verify on every install until each one is upgraded.
Newest-wins can't settle it, because the thief can sign lists too.

**Proposal.** A new field, `revoked.rootFingerprints`. A list that names the very root that signed it is a **stop**:

- **It is final.** HexIDE takes it whatever its issue time, keeps every revocation it already held, and uses no later list
  under that root. Nobody can take it back, the thief included.
- **Third-party add-ins are refused,** with a message to update HexIDE. HexIDE's own keep loading: they also have to match a
  key built into HexIDE, which a stolen root doesn't give anyone.
- **Recovery is a release with a new root,** as in #4109. That release adds the old root to `RetiredRootFingerprints`
  (#6360), so packages signed under it say they need signing again. The two lists do different jobs: that one only chooses
  a message, in a build that already refuses the old root. This one makes a build refuse the root it still trusts.
- **Naming any other root does nothing.** The packer refuses to sign it, so it can't be mistaken for a working stop.

**It can be signed in advance.** A stop signed at a ceremony and kept apart from the root's key can be published within
minutes, even if the key itself is lost. That is why it ignores issue times.

**The cost.** Anyone who gets that file can switch off every third-party add-in until users upgrade, so it has to be guarded.
A thief with the root could do that already, and much worse.

**When.** Soon after the swap, because a build without it can't be stopped this way. The swap doesn't wait for it: the
exposure is the releases between the two. The advance signing waits for a later session with the signing computer.

**Rejected:** a second built-in root that could revoke the first. It is another key to guard for life, and it needs the same
release to recover.

## 5. An everyday revocation key (#5320)

Decided: build it, with its key in GitHub (Jen, 2026-12-22). It gets a change of its own, so it isn't in this one's delta.
Approving the key needs a ceremony.

**The supplement.** A second list, `<address>.supplement` with its own `.sig`, in the same format, signed by an everyday key.
HexIDE refuses whatever **either** list revokes. The everyday key can only add.

That answers the questions #5320 left open:

| Question | Answer |
|---|---|
| Can a stolen everyday key bring back a revoked add-in? | No. It can't touch the root's list. It can drop what it added itself, or refuse other publishers' add-ins that are fine. |
| What do older builds do? | They carry on with the root's list, which keeps its address and format. They miss the supplement until its entries are copied into the root's list at the next ceremony. No second root-signed copy is needed. |
| Where is the root's permission recorded? | In the root's own list, as a new field `revocationKey` with the public key and an expiry date. |
| How is a stolen everyday key replaced? | The next root list names another key. The new supplement is published with it, and the old one stays in force until the new one arrives. |
| What if someone blocks only the supplement? | The root's list says there should be one, so its absence is a failed check. A supplement must carry `nextUpdateUtc`, so an old one shows as overdue. |

**Why the permission isn't a file of its own,** as #5320 first suggested. Nothing in a signature says what kind of file was
signed. The root signs intermediate records, which are read for a `publicKey` field. A separate root-signed record holding a
public key could be offered as an intermediate, and its holder could then sign add-ins. #315's first part refuses one with
no valid id, but one check shouldn't be all that prevents it. In the list, the key sits inside a file no package verifier
accepts.

**Nothing in the supplement applies to a first-party package,** by build hash, id or key (the supervisor's review,
2026-12-22). A build hash in the root's list applies to everyone, HexIDE's own add-ins included. Once `hexide.basic` is a
package, a stolen everyday key could otherwise switch off VB6 support everywhere by listing its hash. Pulling a bad build of
our own stays with the root.

**What else it may not do:** name a root, or carry a `revocationKey`. The packer refuses to sign such a supplement, and
refuses to make a delegation to the root's, the intermediate's or the first-party key.

**The release check** (`publish.yml`) verifies the supplement as well, whenever the served list names a key.

**The key lives in GitHub,** in an environment that only `main` can use, as the first-party signing key's is today. A scheduled
job can re-sign weekly, so `nextUpdateUtc` can be short, and signing a revocation takes minutes. Whoever takes over the
GitHub organisation gets the key, but they could already publish a release, and it can only add revocations. The other choice
was with Jen, on a USB stick or a hardware key, where every revocation and every scheduled re-sign would have needed her.

**When.** Before a second outside publisher joins. Until then, a ceremony for each revocation is workable.

**Rejected:** letting either key sign the one list. A stolen everyday key could then undo any revocation, and every older
build would refuse its lists.

## 6. Reasons (#311 item 3)

A later slice, and it needs no decision now. Reasons go in a new top-level field beside the sets, never inside them, because
turning an entry into an object would make every shipped build refuse the list:

```json
"reasons": [ { "set": "publisherIds", "entry": "acme", "reason": "keyCompromise", "revokedUtc": "…", "note": "…", "url": "…" } ]
```

- **A reason explains; it never changes the refusal.** #311 suggests only warning when a publisher has merely moved on. Such
  a publisher shouldn't be on this list at all. An entry that sometimes means "carry on" makes the list harder to trust.
- `note` is shown as plain text, and `url` only when it is an `https` address on hexide.io.

## 7. What stops what

| Stolen or broken | Today | With sections 2 and 3 | With sections 4 and 5 too |
|---|---|---|---|
| A publisher's key | The next root ceremony | The same | About an hour, for anyone online |
| The everyday key | (none exists) | (none exists) | It can only refuse more third-party add-ins. The next ceremony replaces it. |
| The root's key, used to pin a false list | Never undone | Ends when we take back hexide.io | The same |
| The root's key, used to sign add-ins | Each user has to upgrade | The same | The stop, within about an hour for anyone online |
| hexide.io serves the old list forever | Reads as a working check | Shows as overdue, if the list carries a date | The supplement always carries one |

**A limit to know about** (from #311): package signatures carry no trusted time. Revoking a stolen key refuses everything it
ever signed, the genuine builds included.

## What was checked

- **Read** on main at c0ee1f7b4: `RevocationStore`, `RevocationList`, `PackageVerification`, `IntermediateRecord`, the packer
  and `publish.yml`.
- **Measured** on v0.11.0's own code, with throwaway keys: a build holding one list, then served a newer one signed by
  another root. Both checks failed, the earlier revocation stood, the new one didn't apply, and a restart gave the same.
  Main's code with #315's first part does the same.
- **Reasoned, not run:** everything about code that doesn't exist yet, and the claim that a clock more than a day slow
  usually breaks the secure connection.
