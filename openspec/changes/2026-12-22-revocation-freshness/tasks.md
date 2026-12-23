## 1. Design

- [x] 1.1 The supervisor's security review of design.md (2026-12-22, accepted with two changes, both made).
- [x] 1.2 Jen's three decisions (2026-12-22, proposal.md, "Decisions"), recorded on #315, #5320 and #311.

## 2. A list dated in the future is refused (#315 item 7)

In the first release with the v1 root. A security draft of its own.

- [ ] 2.1 `RevocationStore`: a fetched list issued more than 24 hours after the later of the clock and the bundled list's
  issue time is refused and logged as an error, and the check fails.
- [ ] 2.2 A held list with such a date keeps its revocations, and gives way to a fetched list whose date is acceptable. It
  doesn't when the clock reads earlier than the bundled list's issue time.
- [ ] 2.3 `sign-revocations` refuses to sign one.
- [ ] 2.4 Tests with a set clock: just inside and just outside the bound, a clock reset to an old date, and a held list
  dated ahead.
- [ ] 2.5 TRUST.md says so.

## 3. A list says when its successor is due (#311 item 1)

- [ ] 3.1 `RevocationList.Read` reads `nextUpdateUtc`, and refuses a list where it isn't a time or isn't after `issuedUtc`.
- [ ] 3.2 Options says an overdue list is overdue, in every shipped pack. The log warns.
- [ ] 3.3 A test that an overdue list still revokes, and that add-ins still load.
- [ ] 3.4 Options checked in the running IDE.

## 4. Afterwards

- [ ] 4.1 A change of its own for the root stop (section 4), soon after the swap.
- [ ] 4.2 A change of its own for the everyday key and the supplement (section 5), before a second outside publisher joins.
- [ ] 4.3 Reasons (section 6) get an issue of their own, and #311 closes with what is left of it named.
