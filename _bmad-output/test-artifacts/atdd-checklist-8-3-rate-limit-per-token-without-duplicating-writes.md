---
stepsCompleted: ['step-01-preflight-and-context', 'step-02-generation-mode', 'step-03-test-strategy', 'step-04-generate-tests', 'step-04c-aggregate', 'step-05-validate-and-complete']
lastStep: 'step-05-validate-and-complete'
lastSaved: '2026-12-13'
storyId: '8.3'
storyKey: '8-3-rate-limit-per-token-without-duplicating-writes'
storyFile: '_bmad-output/implementation-artifacts/8-3-rate-limit-per-token-without-duplicating-writes.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-8-3-rate-limit-per-token-without-duplicating-writes.md'
generatedTestFiles:
  - tests/Yello.Tests.Slices/Deployment/TokenRateLimitStandIns.cs
  - tests/Yello.Tests.Slices/Deployment/TokenRateLimitTests.cs
  - tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RateLimit.cs
  - tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RetryRaces.cs
  - tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CreateSpaceRetry.cs
  - tests/Yello.Tests.Slices/Tasks/UnreadableBodyTests.cs
  - tests/Yello.Tests.Isolation/IsolationCaseListTests.Idempotency.cs
  - tests/Yello.Tests.Architecture/ContractCompatibilityTests.RateLimits.cs
  - tests/Yello.Tests.Architecture/ContractSnapshotTests.RateLimits.cs
  - tests/Yello.Tests.Architecture/OperationsRecordTests.RateLimits.cs
  - tests/Yello.Tests.Architecture/ContractSnapshot.cs
inputDocuments:
  - _bmad-output/implementation-artifacts/8-3-rate-limit-per-token-without-duplicating-writes.md
  - tests/TESTING-CONVENTIONS.md
  - _bmad-output/test-artifacts/test-design-qa.md (P-9 :375, P-10 :314, A-12 :363, entry criterion :233)
  - _bmad-output/test-artifacts/test-design-architecture.md (:599)
  - _bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md (AD-18 :224-229, :355)
  - _bmad-output/prds/prd-YelloBMAD-2026-08-15/prd.md (FR-38, NFR-5)
  - _bmad-output/planning-artifacts/epics.md (Story 8.3)
  - _bmad-output/implementation-artifacts/deferred-work.md (:398, :479, :507/:510, :701, :1454)
  - _bmad/tea/config.yaml
---

# ATDD checklist - Story 8.3: Rate limit per Token without duplicating writes

## Summary

- **Stack:** backend (.NET 10, xunit.v3 on Microsoft.Testing.Platform). FR-38 has no browser surface (AC7), so the E2E
  worker produced nothing. Generation mode: AI generation from the story and the code, with no recording.
- **Execution mode:** sequential, by the ATDD agent itself. The step-4 workers would need the whole harness context.
- **Levels follow `tests/TESTING-CONVENTIONS.md` and the story's testing table:**
  - UNIT in `Yello.Tests.Slices` (no database): the partition, the setting, the throttle, the keyed cut-short body.
  - INT in `Yello.Tests.Slices`: partials of `ProjectEndpointTests` and `ActiveSpaceEndpointTests` on
    `MigratedDatabaseFixture`. No new container-backed class, engine, fixture, collection, project or package.
  - ARCH in `Yello.Tests.Isolation` (no database): the idempotency coverage gate on `HostRouteTable`.
  - ARCH/UNIT in `Yello.Tests.Architecture`: compatibility pairs, snapshot facts, the operations record.
- **Dominant finding: Q6's repeated lookup must sit on the bound-refusal path only.** AC4 asks for two things at once:
  - at the bound, the second same-key first use replays instead of answering `409 bound-reached`;
  - below the bound, the loser still loses on the unique index and is rolled back (`409 idempotency-key-in-flight`).

  Both creations serialise on the bound's application lock, and the lock is released only at the first one's commit.
  So a lookup repeated after *every* count always finds the first record. The loser below the bound would then replay,
  the rolled-back creation could not be driven at all, and the existing standing gate
  `ProjectEndpointTests.A_concurrent_first_use_of_one_key_is_applied_once_and_the_loser_answered_409` would turn red.
  The scaffolds are written so that the lookup is repeated only when the count refuses.

## Scaffolds

| File | Methods (cases once active) | ACs | State today |
|---|---|---|---|
| `tests/Yello.Tests.Slices/Deployment/TokenRateLimitTests.cs` (new, no DB) | 6 (17: partition 1, not-a-Token theory 4, setting theory 7, throttle 3, plus 2 in the partition fact) | AC1, AC2, AC6, AC7 | **skipped** (6 reported) |
| `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RateLimit.cs` (partial) | 7 | AC1, AC2, AC3, AC6, AC7 | **1 green - standing gate** (an unmatched bearer is `401` past the limit, never `429`); 6 **skipped** |
| `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RetryRaces.cs` (partial) | 2 | AC4, AC5 | **1 green - standing gate** (the abandoned keyed create retried is applied once); 1 **skipped** |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CreateSpaceRetry.cs` (partial) | 2 | AC4 | **1 green - standing gate** (the losing creation's Space, Membership and Statuses are rolled back; ledger `:701`); 1 **skipped** |
| `tests/Yello.Tests.Slices/Tasks/UnreadableBodyTests.cs` (3 methods added) | 3 (7: keyed theory 5, shared reader 1, anchor 1) | AC5 | **1 green - standing gate** (a readable keyed body keeps its fingerprint and content); 2 **skipped** |
| `tests/Yello.Tests.Isolation/IsolationCaseListTests.Idempotency.cs` (partial, no DB) | 2 (7: gate 1, oracle 6) | AC4 | **green - standing gates** (7) |
| `tests/Yello.Tests.Architecture/ContractCompatibilityTests.RateLimits.cs` (partial) | 4 (10: refusal break 2, refusal growth 2, header break 3, header growth 3) | AC8 | **4 cases green - standing gates** (problem-type and key-length rows run through the existing vocabulary and limit rules); 2 methods **skipped** (header part) |
| `tests/Yello.Tests.Architecture/ContractSnapshotTests.RateLimits.cs` (partial) | 4 | AC8 | **skipped** (4) |
| `tests/Yello.Tests.Architecture/OperationsRecordTests.RateLimits.cs` (partial) | 1 | AC1, AC6, AC10 | **skipped** |

Each skip reason names its AC (`red: AC<n> - <why>`). Every skipped scaffold compiles and asserts the expected behaviour.

### Supporting test code (not cases)

| File | What |
|---|---|
| `tests/Yello.Tests.Slices/Deployment/TokenRateLimitStandIns.cs` (new) | Stand-ins that throw `NotSupportedException` for the product members (`TokenIdOf`, `PartitionOf`, `ReadPermitsSetting`, `DefaultPermitsPerWindow()`, `Window()`, `Throttle(time, window)`). Also the `IRefusalLogThrottle` shape, the `ManualTimeProvider` test clock (no package), and the setting names, limit names and the marker as constants |
| `tests/Yello.Tests.Architecture/ContractSnapshot.cs` | Added the optional `Headers` member (`IReadOnlyList<SnapshotHeader>?`, default `null`) and `SnapshotHeader(Name, Direction)`. Nulls are not written, so `v1.json` and the existing "current" facts are unchanged |
| `ContractSnapshotTests.cs`, `ContractCompatibilityTests.cs` | Made `partial`; nothing else changed |
| `UnreadableBodyTests.cs` | The reader switch moved into `RefusalOfAsync`, which the old and the new theories share. `CutShortBody` takes optional first bytes, so a body can be cut short after it has started, as a timed-out upload is |

### Schema and constraint checks

- **Every Slices case seeds through the product**, except where an existing helper already writes by SQL:
  - `RegisterAsync` makes the Account, the Personal Space and the Owner Membership. `IssueTokenWithIdAsync` and
    `IssueTokenAsync` make the Tokens. `UX_Account_NormalizedEmailAddress` holds because every address is random.
  - `FK_ApiToken_Membership_BoundSpaceId_AccountId` holds: every Token is issued for a Space its Account owns.
  - The at-bound Project case reuses `SeedProjectsAsync`, which writes the table's four columns under the Space's key
    into an existing Space (`FK_Project_Space_SpaceId`), with a test-supplied id (`ValueGeneratedNever`).
  - The at-bound Space case reuses `SeedMembershipsAsync` (the 3.1 constraints listed in `ActiveSpaceEndpointTests.CreateSpace.cs`).
- **The rollback case asserts what the schema allows to remain.** A Status cannot outlive its Space
  (`FK_StatusDefinition_Space_SpaceId`), and neither can a Membership (`FK_Membership_Space_SpaceId`). So "one Space of
  the name and two Memberships" proves the loser left no Space, Membership or Status.
- **The refusal checks read `dbo.AccessRefusal`** through `RefusalKindsAsync`, by `AccountId` and `TargetSpaceId`.
  That table has no RLS policy.
- **The race cases hold the product's own application locks:** `Yello/ProjectsPerSpace/{spaceId:D}` and
  `Yello/SpacesPerAccount/{accountId:D}`. The names are the ones the existing race cases already use. They wait on
  `TaskWire.WaitUntilBlockedOnALockAsync` and never on time.
- **Isolation and Architecture scaffolds need no database.**

## Acceptance criteria coverage

| AC | Covered by | Notes |
|---|---|---|
| AC1 | `ProjectEndpointTests.A_Token_over_its_limit_is_refused_429_...` (red); `The_Token_refusal_is_the_credential_refusals_body_...` (red); `The_resolved_Token_limit_is_logged_at_startup_...` (red); `TokenRateLimitTests.The_Token_permits_setting_...` (red); `OperationsRecordTests.The_record_states_the_Token_limit_...` (red) | Reads and writes both count. The refused write and a foreign-Space read both answer `429`, and neither writes a row or an `AccessRefusal` (AD-3: no oracle, no Space work) |
| AC2 | `ProjectEndpointTests.One_Tokens_limit_leaves_...` (red); `TokenRateLimitTests` partition and not-a-Token theory (red); `A_bearer_that_matches_no_Token_is_answered_401_...` (**green**) | Token B (another Account and Space), Token A2 (same Account and Space) and the Session are served. The anchor: A's first 3 requests are served |
| AC3 | `ProjectEndpointTests.A_keyed_create_refused_429_and_retried_on_a_sibling_Token_...` (red); `A_new_key_first_sent_while_refused_...` (red) | The two-Token technique. No case waits for the window |
| AC4 | `IsolationCaseListTests.Every_state_changing_endpoint_a_Token_reaches_...` and its 6-row oracle (**green**); `ProjectEndpointTests.Two_first_uses_of_one_key_at_one_below_the_bound_...` (red); `ActiveSpaceEndpointTests.Two_first_uses_of_one_creation_key_at_49_...` (red); `ActiveSpaceEndpointTests.A_creation_that_loses_its_key_below_the_bound_rolls_back_...` (**green**) | The Space-scoped rollback is already driven by `A_concurrent_first_use_of_one_key_is_applied_once_and_the_loser_answered_409` (green, asserts one row). The gate uses the Host's own admission predicate, and the variance is counted (exactly one `DestroysItsSpace`) |
| AC5 | `UnreadableBodyTests.A_keyed_body_cut_short_...` theory and fact (red); `A_keyed_body_that_reads_to_its_end_...` (**green** anchor); `ProjectEndpointTests.A_keyed_create_abandoned_while_held_...` (**green**) | The timed-out retry holds whichever outcome happens. The dev phase records which one in the Debug Log |
| AC6 | `TokenRateLimitTests` throttle facts (red); the log assertions in `One_Tokens_limit_leaves_...` and `The_Token_refusal_is_the_credential_refusals_body_...` (red) | One line per partition-window; each line names `api-token` or `credential-hashing`. No bearer value, Token id or Space id appears anywhere in the log. `monitoring.bicep` is not a test (dev phase) |
| AC7 | Session arm of `One_Tokens_limit_leaves_...` (6 Session requests while A is refused); not-a-Token theory (`session`); the unmatched-bearer gate | Client suite untouched. The parity note goes in `TESTING-CONVENTIONS.md` (dev phase) |
| AC8 | `ContractCompatibilityTests.RateLimits` (4 rows green, header rows red); `ContractSnapshotTests.RateLimits` (4 red) | The three plants (remove a `ProblemTypes` member, drop `Retry-After`, lower `MaxKeyLength`) are run against the real files and recorded in the Debug Log by the dev phase |
| AC9 | Not a test. Dev phase: ledger notes | - |
| AC10 | `OperationsRecordTests.RateLimits` (red) for the operations section; the spine note and the conventions section are not tests | - |

## Open-question dependencies (each scaffold built to the recommended option)

| Q | Option | Scaffolds that depend on it |
|---|---|---|
| Q1 | (a) fixed window, 120 per minute, `RateLimiting:TokenPermitsPerWindow` | `TokenRateLimitStandIns.RecommendedPermits`/`RecommendedWindow`; the setting theory; `The_resolved_Token_limit_is_logged_at_startup_...` (expects `120`); `OperationsRecordTests.RateLimits` (reads the constant, expects "per minute" for a one-minute window); `AssertRateLimited` (`Retry-After` within 1..60) |
| Q2 | (a) chained into `GlobalLimiter`, before the route group's filters | `A_Token_over_its_limit_...` (the foreign-Space read is `429` with no `AccessRefusal`: under (b), an endpoint policy, it would still run before the filters, but a route without the policy would not count) |
| Q3 | (a) the same body and type as the credential limit; no IETF headers | `AssertRateLimited` (title "Too many requests."); `The_Token_refusal_is_the_credential_refusals_body_...` (body byte-identical). Under (b), add the IETF headers to `ContractSnapshotTests.RateLimits.ResponseHeaders` |
| Q4 | (a) `ProblemTypes` vocabulary, `Idempotency.MaxKeyLength` limit, `headers` part | all of `ContractSnapshotTests.RateLimits` and `ContractCompatibilityTests.RateLimits`; the `Headers` model member. Under (b), delete the header rows and the header fact |
| Q5 | (a) one line per partition per window; alert threshold > 5 | the throttle facts; `Assert.Single(RefusalLines(log))` in `One_Tokens_limit_leaves_...` (3 refusals in one window, so 1 line); `Equal(2, lines.Count)` in the credential comparison |
| Q6 | (a) repeat the lookup after the count, **on the bound-refusal path only** (see the dominant finding) | `Two_first_uses_of_one_key_at_one_below_the_bound_...`; `Two_first_uses_of_one_creation_key_at_49_...`; `A_creation_that_loses_its_key_below_the_bound_...` (green; turns red under an unconditional repeat) |
| Q7 | (a) the fingerprint catches the cut, the pipeline drops the key, and the reader answers its own `400` | `UnreadableBodyTests` keyed theory and fact (they expect `FingerprintAsync` to return `null`). Under (b), assert the pipeline's `400` instead, and record that |
| Q8 | (a) per Token only | `TokenRateLimitTests.A_Token_principal_is_partitioned_by_its_Token_id` (siblings are 2 partitions); the A2 arm of `One_Tokens_limit_leaves_...`. Under (b), A2 would be refused once the Space ceiling is reached |
| Q9 | (a) no `Retry-After` on `409 in-flight` | none. The timed-out retry loop does not read a `Retry-After` |
| Q10 | (a) a new section in `docs/operations.md` | `OperationsRecordTests.RateLimits` (heading "API rate limits and retries") |

## Placeholders and assumed names the dev phase replaces

1. **`TokenRateLimitStandIns` members**, each throwing until it is pointed at the product:
   - `TokenIdOf(principal)` becomes `ApiTokenPrincipal.TokenIdOf` (returns `Guid?`);
   - `PartitionOf(context)` becomes the partition function (returns `string?`, the Token id in `"D"` format, or `null` for no limiter);
   - `ReadPermitsSetting(configured)` returns the Host's existing `PermitsSetting`;
   - `DefaultPermitsPerWindow()` and `Window()`;
   - `Throttle(TimeProvider, TimeSpan)` returns `IRefusalLogThrottle` with `bool ShouldLog(string limit, string partition)` and `int Tracked`. Replace the interface with the product type, or adapt the product to it.
2. **The Host type name `Yello.Host.ApiTokens.TokenRateLimit`**, and its static members `DefaultPermitsPerWindow` and
   `Window` (a field or property, public or not). `OperationsRecordTests.RateLimits` reads them by reflection.
3. **Configuration:** `RateLimiting:TokenPermitsPerWindow` (environment `RateLimiting__TokenPermitsPerWindow`). The
   wire cases set it explicitly. The dev phase also adds it to `HostProcess.CreateStartInfo` at `1000000` (trap T1).
   That raise is not in the scaffolds.
4. **Limit names in the refusal line:** `api-token` and `credential-hashing`. The marker is `RateLimitRefused`.
5. **The startup line:** the case expects the unusable-value warning to contain `RateLimiting:TokenPermitsPerWindow`
   and `'many'` (the credential limit's message shape). It expects one line to contain both `120` and `Token`.
6. **`IdempotentResponses.FingerprintAsync` returns `null`** for a body Kestrel cannot finish (Q7 (a)). The scaffolds
   hold the result as `object?`, so a `Task<string?>` signature compiles unchanged.
7. **Snapshot names:** the vocabulary is `ProblemTypes`, and the limit is `Idempotency.MaxKeyLength`. The header part is
   `Headers` with `SnapshotHeader(Name, Direction)`, where the direction is `request` or `response`.
   - Request headers: `Authorization`, `Idempotency-Key`.
   - Response headers: `Cache-Control`, `Deprecation`, `Link`, `Location`, `Retry-After`, `Sunset`, `Yello-Role`.
   - Every name must equal the value of some public static string in `Yello.Contracts`. Today `Idempotency.HeaderName`
     and `RoleHeader.HeaderName` exist. The rest need the small catalogue the story allows.
8. **Break kinds chosen where the story says "Removed / Narrowed":**
   - a problem type dropped is `Narrowed`, because it goes through the vocabulary rule;
   - a key length lowered is `Narrowed`;
   - a response header dropped is `Removed`;
   - a request header dropped is `Narrowed`;
   - a header moved from response to request is `Removed`.
9. **Operations section phrases:** the heading contains `API rate limits and retries`. The section must contain:
   - the permits number and "per minute";
   - `429`, `urn:yello:problem:rate-limited` and `Retry-After`;
   - `Idempotency-Key`, `255 characters` and `24 hours`;
   - `idempotency-key-reused` and `idempotency-key-in-flight`.
10. **`IssueTokenWithIdAsync` and `IssuedToken`** are test helpers in `ProjectEndpointTests.RateLimit.cs`. The Token id
    is read from the issuance body's `id`.

## Findings for the dev phase

- **Q6 placement (dominant finding above).** If the dev phase repeats the lookup unconditionally, three things happen:
  the existing `409` standing gate and `A_creation_that_loses_its_key_below_the_bound_...` turn red, and the rollback
  becomes undrivable. Record the choice.
- **The wire cases use `HostProcess.RunAsync`, not `fixture.Hosts.RunAsync`** (the story suggested the latter).
  `HostPool` returns no log and caps a class at two settings sets. Its remarks say a rate-limit case uses
  `HostProcess.RunAsync`. The database is still the class's own, and no new engine starts.
- **A fixed window starts at its partition's first request**, so all of a case's requests fall inside one 60-second
  window. That is why the "one line per window" assertion is deterministic.
- **The idempotency coverage gate is green today** because the Host's admission predicate includes
  `IsSpaceScoped`. It guards a later change that would admit a Token on an Account-scoped write.
- **The timed-out retry case is green today.** The abandoned request either rolled back or committed. The dev phase
  records which one happened (AC5 asks for it in the Debug Log).
- **No `HostProcess` raise yet.** Until T1 adds `RateLimiting__TokenPermitsPerWindow=1000000` there, the limiter's
  first implementation turns Token traffic in every wire suite into `429`s (trap T1). Add the raise in the same change.

## Activation order

The riskiest assumption is first: that the second same-key first use at the bound can replay while the loser below the
bound still loses on the unique index. If that cannot hold, AC4's design moves.

1. **`ProjectEndpointTests.Two_first_uses_of_one_key_at_one_below_the_bound_...`** with the Q6 change on the
   bound-refusal path. Confirm `A_concurrent_first_use_..._409` stays green. Then the Space twin
   `ActiveSpaceEndpointTests.Two_first_uses_of_one_creation_key_at_49_...`, with `A_creation_that_loses_its_key_...`
   still green.
2. **`TokenRateLimitTests`** partition and not-a-Token theory (AC2), then the setting theory (AC1).
3. **`ProjectEndpointTests.A_Token_over_its_limit_...`** (AC1), with the limiter and the `HostProcess` raise. Then
   Isolation `*SurfaceParityTests*` once (T1).
4. **`One_Tokens_limit_leaves_...`** (AC2, AC7), then the two AC3 retry cases.
5. **`TokenRateLimitTests`** throttle facts (AC6), then `The_Token_refusal_is_the_credential_refusals_body_...` and the
   log half of `One_Tokens_limit_leaves_...`. Then `The_resolved_Token_limit_is_logged_at_startup_...`.
6. **`UnreadableBodyTests`** keyed theory and fact (AC5, Q7). Verify that the reader meets the cut again.
7. **`ContractCompatibilityTests.RateLimits`** header rows, then **`ContractSnapshotTests.RateLimits`**: the three
   generator facts, then the re-baseline, then the committed-file fact. Then run the three plants.
8. **`OperationsRecordTests.RateLimits`** with the operations section.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected
and the correction recorded in the Debug Log, not deleted.

## Verification (ATDD phase)

See the story's Dev Notes section "ATDD artifacts" and the run log
`artifacts/test-runs/8-3-rate-limit-per-token-without-duplicating-writes-atdd-slices.log`.

## Next workflow

`bmad-dev-story` on the story file. `bmad-testarch-automate` comes after implementation.
