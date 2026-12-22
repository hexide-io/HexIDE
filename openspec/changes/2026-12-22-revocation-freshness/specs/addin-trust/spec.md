## ADDED Requirements

### Requirement: A revocation list dated in the future SHALL be refused
The IDE SHALL refuse a fetched revocation list issued more than 24 hours after the current time, and SHALL count the check
as failed. The current time SHALL be the later of the computer's clock and the issue time of the list built into the
release. The built-in list SHALL never be refused for its date. `sign-revocations` SHALL refuse to sign a list issued more
than 24 hours after its own computer's clock.

#### Scenario: A signed list dated years ahead
- **WHEN** a validly signed list issued in 2099 is fetched in 2027
- **THEN** it is logged as an error, the check counts as failed, and the list already held stays in force

#### Scenario: The next genuine list
- **GIVEN** a list dated years ahead was refused
- **WHEN** a list issued today is fetched
- **THEN** it becomes active

#### Scenario: A computer whose clock has reset to an old date
- **WHEN** the clock reads earlier than the built-in list's issue time, and a list issued within 24 hours of that issue time
  is fetched
- **THEN** its date is accepted

#### Scenario: A held list dated ahead of the clock
- **GIVEN** the list held was fetched while the computer's clock was years ahead, and the clock is now right
- **WHEN** a list issued today is fetched
- **THEN** it becomes active, and until then the held list's revocations still apply

#### Scenario: An older genuine list while the clock is known to be wrong
- **GIVEN** the clock reads earlier than the built-in list's issue time, and the list held is newer than the built-in one
- **WHEN** an older genuine list is fetched
- **THEN** the list held stays in force, and the check counts as failed

### Requirement: An overdue revocation list SHALL be reported and still apply
A revocation list MAY carry `nextUpdateUtc`, the time by which a newer list is due. Once that time has passed for the list
in use, Options → Add-Ins SHALL say that the list is overdue and since when. The list's revocations SHALL still apply, and
add-ins it doesn't revoke SHALL still load. A list whose `nextUpdateUtc` isn't a time, or isn't after its `issuedUtc`,
SHALL be refused as a list that can't be read in full.

#### Scenario: The same list served past its date
- **WHEN** the list in use is fetched again, unchanged, after its `nextUpdateUtc`
- **THEN** Options says the list is overdue, and everything it revokes is still refused

#### Scenario: A list without the field
- **WHEN** the list in use carries no `nextUpdateUtc`
- **THEN** Options never calls it overdue
