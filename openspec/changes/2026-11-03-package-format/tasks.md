## Design acceptance

- [x] Record the four dated policy decisions and their recorded card ids.
- [x] Draft all seven capability deltas against the current live specs.
- [x] Supervisor accepts container/layout, schema, inventory exclusions and portable extraction limits.
- [x] Supervisor accepts contribution vocabulary, tier derivation and partial-activation rules.
- [x] Supervisor accepts revocation/key rotation, consent identities and invalidation rules.
- [x] Supervisor accepts platform keys, runtime detection, redirect disclosure, cache location/eviction
  and writable-state integrity rules, including adopter-bundled artifacts.
- [x] Supervisor accepts id/path mapping, collisions, override merging and orphan reactivation rules.
- [ ] Supervisor accepts property editors, read/apply wire shapes, persistence and text mapping formats.
- [x] Supervisor accepts compatibility/version ordering and loose-pack migration rules.
- [ ] Supervisor accepts domain-proof wire formats, resolver privacy and registrable-domain handling.
- [x] Supervisor reconciles the narrow suite-dependency reversal with the in-flight profiles design. Accepted on
  2026-12-17, as section 2 of `2026-12-14-first-start-suite-offers/design.md`.
- [x] Supervisor reviews strict validation and design-record guard results.
- [x] Supervisor accepts A8, the first slice: a data package from a local file (accepted 2026-12-22, with additions to
  points 4 and 9, and point 15).

## Implementation (not started)

- [x] A8, part 1: the chain check over bytes, the manifest and archive readers, and the packer verb.
- [ ] A8, part 2: the package store, with install, uninstall, the check at start and the shared revocation refresh.
- [ ] A8, part 3: the Options page and prompt, with packages as a source of themes and keymaps. It waits for point 15's
  colours, which #7491's owner is adding.
- [ ] Implement shared manifest/schema validation, inventory verification and transactional installer.
- [ ] Implement contribution classification and add-in integration, preserving host lifecycle APIs.
- [ ] Implement shared signatures/revocation, disclosure, exact-build consent and re-verification.
- [ ] Implement bundled/download/detected acquisition, prerequisites and per-user caching.
- [ ] Implement layering, overrides, orphan retention and compatibility refusal.
- [ ] Implement theme/keymap/language migration while preserving payload semantics.
- [ ] Implement contained profile suite dependencies and consented first-start offers (#2904).
- [ ] Implement the separate unsigned-server setting and session notices (#2945).
- [ ] Implement property providers and declarative text persistence.
- [ ] Implement key-bound domain proofs and verified/unverified link presentation.
- [ ] Add behaviour tests with demonstrated pre-change failures, including Linux helpers; validate
  actual property bytes, stale revisions, cache tampering and deterministic HTTPS/DNS failures.
- [ ] Verify install/update disclosure, unsigned-session markers, link rendering, incompatible states
  and orphan recovery against the running IDE; localize all new UI strings.
- [ ] Update living feature/coverage docs only as implementation ships; archive through OpenSpec after
  completion and inspect every merged Purpose and requirement body.
