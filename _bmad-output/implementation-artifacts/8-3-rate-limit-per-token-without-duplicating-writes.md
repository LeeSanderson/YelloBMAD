---
baseline_commit: 93442f21ce3c896cf7eb81300de32e85e239ecea
---

# Story 8.3: Rate limit per Token without duplicating writes

Status: done

Epic: 8, Drive Yello from a script (the third and last of three stories)
Story key: `8-3-rate-limit-per-token-without-duplicating-writes`

**Requirements owned.** `epics.md:396` (Story Coverage Index): **FR-38**, **AR-25**, **AR-39**, **NFR-5**. Also:

- **AD-18**: every state-changing request is idempotent under retry. Rate-limit refusals are machine-readable and carry
  `Retry-After`. Rate limiting is partitioned per Token (`ARCHITECTURE-SPINE.md:224-229`, with the 3.3 variance for
  Space deletion).
- **AR-39** and the spine's Operations row (`ARCHITECTURE-SPINE.md:355`): free-tier exhaustion and rate-limit refusals
  are the two operational signals worth alerting on.
- **NFR-5** (`prd.md:716-720`): every refusal carries a machine-readable reason, and retrying a write that timed out does
  not apply it twice.
- **CAP-38** (`specs/spec-yello/acceptance-criteria.md:373-377`), the spec form of FR-38.
- **Test design:**
  - **P-9**, P1, INT: rate limiting per Token with `Retry-After`; one Space cannot exhaust another
    (`test-design-qa.md:375`, "Values unknown").
  - **P-10**, P0, INT: a replayed `Idempotency-Key` returns the original response without re-applying (`:314`). It
    exists since story 2.1. This story extends it to the rate-limited retry and the timed-out retry.
  - **A-12**, ARCH: no slice re-implements idempotency (`:363`). The limiter is pipeline code too.
  - Entry criterion "**Rate limiting:** FR-38 values chosen" (`test-design-qa.md:233`, `:500`;
    `test-design-architecture.md:599`). **This story chooses them** (Q1).
  - Weekly tier: "Rate-limit saturation" (`test-design-qa.md:430`). Out of scope here: see "Not in scope".
- **UX:** `EXPERIENCE.md:277` ("Rate limited | API only | No browser surface") and `:539` (UJ-7 failure path).

**What 8.3 is.** It adds **the per-Token rate limit** to the API surface, and it closes the last gaps in "a retry never
applies a write twice". Most of the idempotency half exists already (story 2.1's pipeline step). This story:

- adds a per-Token request limit, partitioned by the Token's id claim, answering the existing `429 rate-limited`
  problem with `Retry-After`;
- proves that a refused request applies nothing, and that a retry after a refusal or a timeout applies the write once;
- fixes the three idempotency defects the ledger holds against 8.3 (same-key concurrent creation at the bound, its
  untested rollback, and the `500` on a cut-short keyed body);
- makes the per-Token refusals part of the AR-39 alert, without letting a refusal flood exhaust the log cap;
- publishes the refusal: the `v1` contract snapshot (through its generator) and `docs/operations.md`.

**Not in scope:**

- A rate limit on the browser (Session) surface. There is none, by AC7. The two credential-hashing endpoints keep their
  existing limit (story 1.6) unchanged in behaviour.
- A Session-scoped limit on refusal traffic, a pre-authentication limiter for bearer guesses, Token expiry or a Token
  count bound, and a bound on assignment email. See the ledger table: each is left with its reason.
- A Weekly rate-limit saturation run (`test-design-qa.md:430`). This story builds the limit and its INT cases. The
  saturation run belongs to the Weekly tier and the epic 8 retrospective.
- A new NuGet package. Rate limiting is in the shared framework (`Microsoft.AspNetCore.RateLimiting`,
  `System.Threading.RateLimiting`), as story 1.6 already uses.
- A `v2`, or any breaking change to `v1`. Everything this story adds to the contract is growth.
- Any Blazor client change.

## Story

As the operator,
I want the API bounded per Token,
so that one consumer cannot exhaust the deployment and a retry never applies a write twice.

## Acceptance Criteria

1. **A Token over its rate is refused with a distinct, documented refusal that states when to retry** (FR-38 AC1;
   AD-18; NFR-5; P-9).
   - Every request **authenticated by an API Token** counts against that Token's limit: reads and writes, on every route
     that admits a Token (`ApiTokenAuthentication.AdmitsTokens`). The limit and window are Q1's values, configurable
     under `RateLimiting:TokenPermitsPerWindow`, with the resolved value logged at startup next to the credential
     limit's line (`Program.cs:415-421` is the pattern, including the "unusable value" warning).
   - The first request over the limit, and every one after it inside the window, answers **`429`**,
     `application/problem+json`, `type` `urn:yello:problem:rate-limited` (`ProblemTypes.RateLimited`, which exists),
     `title` "Too many requests.", and a **`Retry-After`** header in whole seconds, at least `1` and at most the window,
     read from the lease's `MetadataName.RetryAfter` (Q3).
   - The body is byte-identical to the credential limit's `429`. It carries no `traceId`, no `Yello-Role` header and no
     Token or Space identifier.
   - A refused request does **no** Space work: no Space resolution, no `AccessRefusal` row, no idempotency lookup or
     record, and no handler. The limiter runs in middleware (`UseRateLimiter`, `Program.cs:438`), before the route
     group's endpoint filters. Assert this with the database: no row written, and no `AccessRefusal` for the refused
     request.
   - **Documented** (Q10): `docs/operations.md` gains a section for API consumers with the limit, the window, the `429`
     body, `Retry-After`, and how to retry safely with `Idempotency-Key`. `OperationsRecordTests` checks that the
     documented numbers equal the code's constants.

2. **The limit is partitioned per Token, so one Space's consumption cannot exhaust another's** (FR-38 AC2; AD-18;
   ledger `:398`).
   - The partition key is the Token's **id claim** (`ApiTokenPrincipal.TokenIdClaimType`, `urn:yello:claim:token-id`),
     read off the authenticated principal. Never the bearer value, which must reach no log and no limiter key (AR-34,
     NFR-6). Add a reader `ApiTokenPrincipal.TokenIdOf(ClaimsPrincipal)` beside `Of`, and remove the "for story 8.3"
     remark from the class.
   - A request that a Token did not authenticate gets **no** per-Token limiter: a Session request, an anonymous request,
     and a request whose bearer matched nothing (it continues unauthenticated, `ApiTokenAuthenticationHandler.cs:48-51`,
     and is answered `401` by the pipeline).
   - **Wire proof, in an existing Slices class:** with the limit lowered for the case, Token A in Space A exhausts its
     limit and is refused `429`. Then, inside the same window:
     - Token B, bound to Space B (another Account), is served `200`;
     - Token A2, a second Token of the same Account bound to Space A, is served `200` (the partition is the Token, not
       the Space or the Account; see Q8);
     - the same Account's **Session** on Space A is served `200` (AC7).
   - Anchor the case so that a limiter refusing everything fails it: the first `n` requests of Token A answer `200`.
   - **Pure proof, no database** (beside `tests/Yello.Tests.Slices/Deployment/RateLimitPartitionTests.cs`): the
     partition function returns the Token id for a Token principal and "no limiter" for a Session principal, an
     anonymous principal and a principal with no id claim.

3. **A rate-limited client that retries never applies a write twice** (FR-38 AC3; AD-18; P-10).
   - A write refused `429` applied nothing (AC1). A retry of it, with the same `Idempotency-Key`, is then served as a
     first use: it applies once and is recorded.
   - **Wire proof without waiting for the window** (deterministic, no wall clock): the `Idempotency-Key` namespace is
     (Space, Account) (`ActiveSpaceResolution.Idempotency.cs:53-54`), so two Tokens of one Account in one Space share it.
     Token A sends a keyed create and gets `201`. Token A is then exhausted, and the same keyed create is refused `429`.
     Token A2 (same Account, same Space) sends the same keyed create: it answers the **original** `201` body and
     `Location` (a replay), and the database holds exactly **one** row. A third case sends a *new* key on Token A while
     it is refused, then the same new key on Token A2: one row, applied once.
   - Do **not** add a case that sleeps until the window resets. If the dev phase decides one is needed, it goes in a
     `DisableParallelization` collection (CLAUDE.md, "Timing tests"), and the decision is recorded.

4. **Every state-changing endpoint accepts an `Idempotency-Key`, and a replay returns the original response without
   re-applying** (FR-38 AC4; AR-25; AD-18; P-10).
   - **Gate on the real Host's endpoint table** (Isolation, no database, beside `IsolationCaseListTests`): every
     endpoint that admits a Token and maps `POST`, `PUT`, `PATCH` or `DELETE` is Space-scoped, so the pipeline's
     idempotency step runs on it. The one recorded variance is the route carrying `DestroysItsSpace` (AD-18's 3.3
     variance: it validates and looks up the key, and records nothing). Planted oracle: a synthetic Token-admitting
     state-changing endpoint without `{spaceId}` must be reported.
   - **Same-key concurrent creation at one below the bound** (ledger `:507`, with the 3.1 note at `:510`). Today the key
     lookup runs before the bound count, so the second of two concurrent first uses of one key at `limit - 1` waits at
     the count, sees the first's commit, and answers `409 bound-reached` though its own request succeeded. **Fix: when
     the request carries a key, repeat the lookup after the bound count**, and replay if the record is now there. Apply
     the same fix to Space creation's Account-scoped key (`ActiveSpaceResolution.Creation.cs`, where the lookup runs
     before the Account's lock).
   - **The rolled-back creation is driven** (ledger `:701`). Hold the first of two first uses of one key below the bound
     at its commit (wait on `LCK_M_%`, never on time), let the second reach `TryRecordAsync` and lose the unique index:
     it answers `409 idempotency-key-in-flight`, and its Space, Membership and Statuses (for Space creation) or its
     Project/Task (for a Space-scoped creation) are **rolled back**. Assert the row counts.
   - Both concurrency cases are deterministic race tests (CLAUDE.md, "Race tests must be deterministic"), in existing
     classes (`ProjectEndpointTests.Idempotency.cs`, `ActiveSpaceEndpointTests.CreateSpaceBound.cs`).

5. **A write that timed out is not applied twice when retried** (FR-38 AC5; NFR-5 third bullet).
   - **Cut-short body with a key** (ledger `:1454`): `IdempotentResponses.FingerprintAsync` hashes the body before the
     endpoint reads it, so a body Kestrel cannot finish (a client that timed out mid-upload) throws
     `BadHttpRequestException` out of the pipeline and answers `500 unexpected-failure`. Without a key the same request
     answers the route's own `400` (`UnreadableBodyTests`). **Fix per Q7:** the keyed request answers the route's own
     `400`, records nothing, and leaves nothing applied. Extend `tests/Yello.Tests.Slices/Tasks/UnreadableBodyTests.cs`
     (no database) with the keyed variant of its cases.
   - **Timed-out retry, wire proof** (existing idempotency class): a keyed create is held inside its transaction (a
     test connection holds a conflicting lock; wait on `LCK_M_%`), and the client gives up (cancel the request). Release
     the lock. Retry the same key until it is no longer `409 idempotency-key-in-flight` (bounded attempts, no fixed
     sleeps; poll the database state, not the clock). The final answer is `201`, and the database holds **exactly one**
     row, whether the first attempt committed (the retry is a replay) or rolled back on the abort (the retry is a first
     use). Record which one happened in the Debug Log. `ServeAsync` completes with `CancellationToken.None` once the
     endpoint has returned (`ActiveSpaceResolution.cs:250-252`), so both outcomes are possible and both must hold.

6. **Rate-limit refusals are one of the two alerted operational signals** (FR-38 AC6; AR-39; spine `:355`; ledger
   `:479`).
   - A per-Token refusal writes the same `RateLimitRefused` marker the credential limit writes
     (`RateLimitLog.cs:25-29`, EventId 1030), so the existing log alert (`infra/modules/monitoring.bicep:45-82`, query
     `Log_s has "RateLimitRefused"`) counts both. The line names **which** limit refused (`api-token` or
     `credential-hashing`) and nothing else: no Token id, no Space id, no address, nothing submitted.
   - **The line is throttled** (Q5): at most one line per partition per window, so a script hammering past its limit
     cannot fill the 0.1 GB daily cap (`monitoring.bicep:22-24`) and blind the alert. The throttle state is bounded in
     memory (entries for windows that have ended are dropped).
   - `monitoring.bicep`: the alert's display name covers both limits; its threshold is set per Q5 and the comment
     explains the unit (one line per refused partition-window). The free-tier alert (`infra/modules/sql.bicep:79-97`)
     is the other signal and is unchanged. Run `az bicep build` (and its linter) on the changed module if the CLI is
     present; otherwise record that it was not run. Never deploy.
   - **Log proof:** a wire case (the AC2 case can carry it) refuses one Token several times in one window and finds
     exactly one `RateLimitRefused` line naming `api-token`, and no line containing the bearer value or the Token id.
     A pure test of the throttle covers "a new window logs again" and "another partition logs independently" without
     waiting: the throttle takes the current instant from the injected `TimeProvider` (registered at `Program.cs:325`),
     and the test supplies its own. Do not add a package for a fake clock; a small test subclass of `TimeProvider` is
     enough.
   - New log methods take the next free EventIds (the highest used today is **1061**).

7. **There is no browser surface for rate limiting** (FR-38 AC7; `EXPERIENCE.md:277`).
   - A Session request never meets the per-Token limiter, on any route, however many requests the Account's Tokens make
     (AC2's Session arm).
   - No client change: no `RefusalCopy` entry, no component, no route constant. The Client suite is not touched.
   - The isolation suite's surface parity sweep stays green: the `429` is Token-only by design and is not a parity
     difference, because every wire suite raises the limit out of the way (`HostProcess`, see trap T1). State this in
     the "API parity" section of `tests/TESTING-CONVENTIONS.md`.

8. **The refusal and every new header are `v1` growth, written into the snapshot by its generator** (FR-37; AD-19; the
   orchestrator's instruction).
   - `tests/Yello.Tests.Architecture/ContractSnapshots/v1.json` has no part for headers or problem types today (8.2;
     ledger `:1466`, `:1467`). Per Q4, the generator gains:
     - a `problemTypes` vocabulary: every `ProblemTypes` URI, read from the class, never copied;
     - `Idempotency.MaxKeyLength` (255) in `limits`, so lowering it fails as narrowed input;
     - a `headers` part: the request headers the API reads (`Authorization`, `Idempotency-Key`) and the response headers
       it promises (`Retry-After`, `Location`, `Yello-Role`, `Deprecation`, `Sunset`, `Link`, `Cache-Control`), each
       from a constant in `Yello.Contracts` (add a small catalogue there if a name has no constant yet).
   - The compatibility rule (`ContractCompatibility.Breaks`) treats a dropped problem type, a dropped header and a lower
     key length as breaks of the existing kinds (Removed / Narrowed), and a new one as growth. Each new shape gets a
     synthetic pair in `ContractCompatibilityTests` (8.2's rule: a gate that skips a shape lets a plant through).
   - The snapshot is regenerated **only** through the additive re-baseline (`TESTING-CONVENTIONS.md:1216-1227`). Never
     edit `v1.json` by hand. The re-baseline must not report a break.
   - Plants, each restored from saved content in a `finally`: remove a `ProblemTypes` member, drop `Retry-After` from the
     header catalogue, lower `Idempotency.MaxKeyLength`. Each must fail with its kind named. Record the output in the
     Debug Log.

9. **Ledger entries carried in are closed, accepted or re-owned** (see "Ledger entries carried in" below). Each gets a
   dated note in `deferred-work.md`: CLOSED (with the test), ACCEPTED (with the reason), or RE-OWNED (with the new
   owner). Every entry owned by **epic 8** that this story does not take is RE-OWNED to **epic-8-retrospective**.

10. **Records.**
    - `ARCHITECTURE-SPINE.md`: one additive dated note (story 8.3) under AD-18: the per-Token limit and its values, the
      partition (Token id claim; never the bearer), the order (after authentication, before the route group's
      filters), the refusal body, the throttled log line, the repeated key lookup after a bound count, and the keyed
      cut-short body.
    - `tests/TESTING-CONVENTIONS.md`: a section "Rate limits and retries": the `RateLimiting__TokenPermitsPerWindow`
      setting that `HostProcess` raises and how a case lowers it, the two-Token replay technique (AC3), and the
      lock-held timed-out retry technique (AC5). Add the AC7 note to "API parity".
    - `docs/operations.md`: the consumer section (AC1) and the alert change (AC6), including the cost table line for the
      log alert if its name changes.
    - Comments follow `CLAUDE.md`: why, never story, AC, requirement or ledger ids in code. Test traits carry ids
      (`FR-38`, `AR-25`, `AR-39`, `AD-18`, `NFR-5`, `P-9`, `P-10`).

## Tasks / Subtasks

- [x] **T1. The per-Token limiter** (AC1, AC2)
  - [x] `ApiTokenPrincipal.TokenIdOf`; drop the "for story 8.3" remark.
  - [x] New `Yello.Host/ApiTokens/TokenRateLimit.cs` (name free): config key, default (Q1), `ReadPermitsSetting`
    (reuse the credential limit's parsing rules, ideally one shared helper), and the partition function.
  - [x] Wire it into the one `AddRateLimiter` call (Q2): chain a per-Token fixed-window partition into
    `GlobalLimiter` with `PartitionedRateLimiter.CreateChained`, keyed by `TokenIdOf`, `GetNoLimiter` otherwise. Keep
    the credential concurrency limiter and the named policy exactly as they are.
  - [x] One `OnRejected` serves both limiters: share the uniform `429` body and `Retry-After`, and pass which limit
    refused to the log line (AC6). Consider moving the refusal out of `CredentialHashingRateLimit` into a shared
    `RateLimitRefusal` so neither limiter owns the other's answer.
  - [x] Startup log of the resolved Token limit (+ unusable-value warning), next EventIds after 1061.
  - [x] `HostProcess` raises `RateLimiting__TokenPermitsPerWindow` to `1000000` beside the credential setting
    (`tests/Yello.Tests.Shared/HostProcess.cs:262-267`), with the same "a case that is about the limit sets its own"
    comment.
  - [x] Pure partition tests; wire cases for AC1 and AC2 as a new partial of an existing Slices class (for example
    `ProjectEndpointTests.RateLimit.cs`), through `fixture.Hosts.RunAsync` with the limit lowered.
- [x] **T2. Retry after a refusal** (AC3): the two-Token replay cases, in the same partial as T1's wire cases.
- [x] **T3. Idempotency gaps** (AC4, AC5)
  - [x] Isolation gate: every Token-admitting state-changing endpoint is Space-scoped (one variance), with a plant.
  - [x] Repeat the key lookup after the bound count (Space-scoped creation bound and Space creation). Deterministic
    `LCK_M_%` race cases for `:507`/`:510` and the rolled-back creation (`:701`).
  - [x] Keyed cut-short body (Q7) and its `UnreadableBodyTests` cases.
  - [x] Timed-out retry wire case.
- [x] **T4. The operational signal** (AC6): throttled `RateLimitRefused` with the limit's name; pure throttle tests;
  the log assertion in the wire case; `monitoring.bicep` display name and threshold (Q5); `az bicep build` if present.
- [x] **T5. The contract** (AC8): `problemTypes` vocabulary, `Idempotency.MaxKeyLength` limit, `headers` part; rule
  and synthetic pairs; additive re-baseline; three plants recorded.
- [x] **T6. Ledger** (AC9), dated notes per the table below.
- [x] **T7. Records** (AC10): spine note under AD-18, conventions section and parity note, operations sections and
  `OperationsRecordTests` extension.
- [x] **T8. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Architecture whole. Isolation filtered to `*IsolationCaseListTests*` (no database), and to
    `*SurfaceParityTests*` once (the sweep must not meet a `429`). Slices filtered to the touched classes
    (`*ProjectEndpointTests*`, `*ActiveSpaceEndpointTests*`, `*TaskEndpointTests*` only if touched, `*UnreadableBodyTests*`,
    `*RateLimitPartitionTests*`, `*SessionEndpointTests*` for the credential limit's unchanged `429`).
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`,
    `--max-parallel-test-modules 1`), in the background, logged to
    `artifacts/test-runs/8-3-rate-limit-per-token-without-duplicating-writes-develop.log`.

### Review Findings

- [x] [Review][Patch] The refusal-log throttle rescanned every entry under its lock on almost every refusal during a many-partition flood (O(n) per call) [Yello.Host/RefusalLogThrottle.cs:46]
- [x] [Review][Patch] `OperationsRecordTests` did not hold the documented `Retry-After` upper bound (60) or the alert threshold (5) to the code and the bicep module [tests/Yello.Tests.Architecture/OperationsRecordTests.RateLimits.cs:39]
- [x] [Review][Patch] Comments this diff rewrote kept requirement ids, story/AC ids or open-question references [infra/modules/monitoring.bicep:45; Yello.Host/RateLimitLog.cs:4; tests/Yello.Tests.Architecture/RefusalBoundaryGateTests.cs:526]
- [x] [Review][Patch] ATDD-phase test comments left stale or narrative ("until it is written", "once it exists", "no test drove before", "proposed values") [tests/Yello.Tests.Architecture/ContractCompatibilityTests.RateLimits.cs:12; :88; ContractSnapshotTests.RateLimits.cs:92; tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RateLimit.cs:242; Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CreateSpaceRetry.cs:87; Deployment/TokenRateLimitTests.cs:92]
- [x] [Review][Defer] `Retry-After` is the whole-window estimate, and the wire cases accept the 1-second fallback [Yello.Host/RateLimitRefusal.cs:42] — deferred, low severity
- [x] [Review][Defer] The fingerprint catches only `BadHttpRequestException`, not an HTTP/2 reset or abort cancellation [Yello.Host/Spaces/IdempotentResponses.cs:84] — deferred, low severity
- [x] [Review][Defer] Invitation acceptance's fingerprint has no null guard (unreachable today) [Yello.Host/Spaces/ActiveSpaceResolution.Invitation.cs:299] — deferred, low severity
- [x] [Review][Defer] A request answered by the repeated key lookup also logs "bound reached" [Yello.Host/Spaces/ActiveSpaceResolution.Bound.cs:62] — deferred, low severity
- [x] [Review][Defer] The throttle reads wall-clock UTC, not a monotonic timestamp [Yello.Host/RefusalLogThrottle.cs:50] — deferred, low severity
- [x] [Review][Defer] The throttle's log window copies the two limits' windows instead of deriving from them [Yello.Host/RateLimitRefusal.cs:30] — deferred, low severity
- [x] [Review][Defer] The per-Token limit depends on `Chain` running after `Configure`, with no gate [Yello.Host/ApiTokens/TokenRateLimit.cs:87] — deferred, low severity
- [x] [Review][Defer] Header names are compared case-sensitively by the compatibility rule [tests/Yello.Tests.Architecture/ContractCompatibility.cs] — deferred, low severity
- [x] [Review][Defer] The header catalogue is not tied to what the Host reads or emits [Yello.Contracts/ApiHeaders.cs:57] — deferred, low severity
- [x] [Review][Defer] The Isolation idempotency gate checks the `{spaceId}` pattern, not the idempotency step [tests/Yello.Tests.Isolation/IsolationCaseListTests.Idempotency.cs:53] — deferred, low severity
- [x] [Review][Defer] The startup-log case matches any line holding "120" and "Token" [tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RateLimit.cs] — deferred, low severity
- [x] [Review][Defer] The rate-limit wire cases assume one fixed window covers each case [tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RateLimit.cs] — deferred, low severity
- [x] [Review][Defer] The timed-out retry case polls and retries with no delay [tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RetryRaces.cs:150] — deferred, low severity
- [x] [Review][Defer] The 49-Space race cases commit their holder transaction [tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CreateSpaceRetry.cs:70] — deferred, low severity
- [x] [Review][Defer] A same-key overlap refused by the handler (not the bound) is still told its own write failed [Yello.Host/Spaces/ActiveSpaceResolution.cs:239] — deferred, pre-existing (owner epic-8-retrospective)
- [x] [Review][Defer] The refusal-log throttle is per partition, so many client addresses still write many lines, with no overall cap [Yello.Host/RefusalLogThrottle.cs] — deferred, recorded design choice (owner epic-8-retrospective)

## Ledger entries carried in (`deferred-work.md`, line numbers as of `1d9e2b1`)

**Owned by story 8.3** (including entries re-owned to 8.3 by story 2.9 on 2026-10-28). Each must be closed, accepted or
re-owned by this story.

| Ledger line | Severity | Entry | What 8.3 does, and why |
|---|---|---|---|
| `:398` | low | The per-Token rate limit partitions by the Token's id claim | **Take** (AC2, T1). It is the core of FR-38. |
| `:1454` | low | An `Idempotency-Key` request with a cut-short body answers `500` from the fingerprint's body hash | **Take** (AC5, T3, Q7). A cut-short body is what a client that timed out sends, so it is inside "a write that timed out". |
| `:507` (+ `:510`) | low | Two concurrent creates with one key at one below the bound: the second is told the Space is full (and the Space-creation twin) | **Take** (AC4, T3, Q6). "Without duplicating writes" covers telling a client its own successful write failed: its natural reaction is a second write. The fix (repeat the lookup after the count) is named in the entry. |
| `:701` | low | No test drives a creation whose rows are saved and then rolled back | **Take** (AC4, T3). The entry ties it to `:507`; same overlap, same class. |
| `:479` | medium | One Warning line per rate-limit refusal can exhaust the daily log cap | **Take** (AC6, T4, Q5). The per-Token limit adds a second, script-driven source of refusals. Without a throttle, AC6's alert goes blind exactly under attack. |
| `:368` | low | The per-request revocation read runs ahead of the rate limiter | **Leave: ACCEPTED.** The per-Token limiter must run after authentication, because its partition is the authenticated Token's id. The same ordering puts the Token lookup ahead of it. The cost is one primary-key read. Record the decision in the spine note. |
| `:415` | low | Any caller can make the Host read the `ApiToken` index once per well-formed guess | **Leave: RE-OWNED to epic-8-retrospective.** A guess has no Token id, so FR-38's per-Token limit cannot partition it. Refusing it before the seek needs a pre-authentication, per-address limiter on bearer-carrying requests: new behaviour beyond FR-38. One indexed seek per guess is cheap. |
| `:333` | low | The refusal purge is one unbatched delete, and refusal rows are written without throttle | **Leave: RE-OWNED to epic-8-retrospective.** The per-Token limit already caps refusal rows written through a Token (a Token bound to another Space is a recorded refusal, and it now counts). A limit on **Session** refusal traffic is a browser-surface limit, which AC7 excludes. Batching the purge is storage work with no measurement behind it yet. |
| `:488` | low | `IdempotencyRecord` rows of a quiet Space are never deleted | **Leave: RE-OWNED to epic-8-retrospective.** The stock is bounded by one Space's last 24 hours of keyed writes, and it is never read after expiry. Growth has not been measured, because the Weekly load sends no keys. The per-Space purge shape is known if it matters. |
| `:404` | low | Tokens never expire, and an Account may hold any number | **Leave: RE-OWNED to Lee.** Expiry and a count bound are product decisions (story 1.8 Q7/Q8; AD-25 forbids inventing a bound silently). Add to the note: with no count bound, N Tokens get N times the limit (Q8). |
| `:890` | medium | An assignment email has no bound | **Leave: RE-OWNED to Lee / PM**, with the Invitation entry `:777-778` (Lee's Q10 (a)). A send limit is new product behaviour on the browser surface. Add to the note: on the Token surface, the per-Token limit now caps it at the Token's rate. |

**Owned by "epic 8" and inside this story's scope.**

| Ledger line | Entry | What 8.3 does |
|---|---|---|
| `:1466` | The response scan does not follow enums or dictionary values, and `ProblemTypes` URIs are not a snapshot vocabulary | **Take the `ProblemTypes` half** (AC8, Q4): the `429`'s type must be locked. The enum and dictionary half is unrelated to this story: RE-OWN that half to epic-8-retrospective. |

**Owned by "epic 8" but outside this story's ACs. Leave them; each is RE-OWNED to epic-8-retrospective.**

| Ledger line | Entry | Why it is left |
|---|---|---|
| `:1432` | The Weekly envelope's `edit-token` class has not run yet | A Weekly measurement, not a behaviour. Note: its Token traffic is raised past the new limit by `HostProcess`, so the limit does not distort it. |
| `:1451` | The Development exception path is untested | Unrelated to rate limiting or idempotency. |
| `:1459` | With a second served version, the sync upgrade must accept either subprotocol | Versioning; no second version exists. |
| `:1463` | The snapshot generator ignores the version for every part but routes | Versioning. The new parts this story adds inherit the same limitation; say so in the re-owned note. |
| `:1467` | The snapshot does not link a route to the response type or status it answers with | The `429` is a pipeline answer on every Token route, not one route's status. AC8 locks it through the problem-type vocabulary and the header part instead. |
| `:1468` | The catalogue rules accept contradictory entries | Versioning. |
| `:1476` | The subprotocol gate compares the catalogue with itself | Versioning. |
| `:1481` | CORS does not expose the deprecation headers | Scripts are unaffected. Note in the re-owned entry that `Retry-After` is not a CORS-safelisted response header either, so a cross-origin browser caller of the credential limit cannot read it. That is the same decision. |

Closed entries owned by epic 8 (`:1431`, `:1438`) need nothing.

**Related, owned elsewhere. Note only, do not touch:** `:188-207` (the credential limit, closed by 1.6; its uniform `429`
must not change); `:313`, `:328` (the credential partition behind a proxy; closed by 1.10); `:465` (the rate-limit log
alert's query has not been observed in Azure; Lee, P6; this story changes the alert, so the observation still applies);
`:777-778` (Invitation issue limit; Lee / PM).

## What already exists - do not rebuild it

| Concern | Where | What 8.3 does |
|---|---|---|
| The rate limiter | `Program.cs:304-312` (`AddRateLimiter` once, from `CredentialHashingRateLimit.Configure`), `:434-438` (`UseAuthentication` then `UseRateLimiter`). | Add the per-Token limiter to the same options. Keep the order. |
| The credential limit | `Yello.Host/Sessions/CredentialHashingRateLimit.cs`: a global concurrency limiter for the two endpoints, a per-address fixed-window named policy, and `RefuseAsync` (uniform `429`, `Retry-After` from `MetadataName.RetryAfter`, `RateLimitLog.Refused`). | Its behaviour does not change. `options.OnRejected` and `options.GlobalLimiter` are single slots: share them (Q2). |
| Refusal log line | `Yello.Host/RateLimitLog.cs` (EventIds 1021, 1022, 1030). `RateLimitRefused` is the alert's marker. | Keep the marker; add the limit's name; throttle (Q5). |
| Log alert | `infra/modules/monitoring.bicep:45-82` (`> 20` lines in 15 minutes); cost line in `docs/operations.md` section 2. | Display name and threshold (Q5). |
| Token principal | `Yello.Host/ApiTokens/ApiTokenPrincipal.cs`: three claims; the id claim exists for this story. | `TokenIdOf`. |
| Token admission | `ApiTokenAuthentication.AdmitsTokens` (`ApiTokenAuthenticationHandler.cs:110-112`). A bearer on a route that does not admit Tokens authenticates nothing. | The limiter keys on an authenticated Token principal, so admission is already applied. |
| Idempotency | `Yello.Host/Spaces/ActiveSpaceResolution.Idempotency.cs` (lookup, replay, `422` reused, `409` in flight), `IdempotentResponses.cs` (key reading, fingerprint, capture, replay), `IIdempotencyStore.Retention` 24 h, `Idempotency.HeaderName` / `MaxKeyLength` 255 in `Yello.Contracts/Idempotency.cs`. Order in `ServeAsync` (`ActiveSpaceResolution.cs:214-255`): presence bound, key lookup, creation bound, endpoint, record, commit with `CancellationToken.None`. | Repeat the lookup after the creation bound when keyed (Q6). Catch the unreadable body in the fingerprint (Q7). |
| Space creation key | `ActiveSpaceResolution.Creation.cs`, `AccountIdempotencyStore`. | Same repeated lookup (`:510`). |
| Unreadable body | Every body reader catches `BadHttpRequestException` and answers its route's `400` (`4d2f13f`); `tests/Yello.Tests.Slices/Tasks/UnreadableBodyTests.cs` (no database). | Keyed variant (Q7). |
| Wire Host settings | `tests/Yello.Tests.Shared/HostProcess.cs:262-267` raises `RateLimiting__PermitsPerWindow` for every wire suite; a case's own `settings` win. `HostPool` / `fixture.Hosts.RunAsync(connectionString, settings, …)`. `SessionEndpointTests.cs:772-800` lowers the limit for one case. | Same for the Token setting (trap T1). |
| Contract snapshot | `tests/Yello.Tests.Architecture/ContractSnapshot.cs`, `ContractSnapshots.cs`, `ContractShapes.cs`, `ContractInputs.cs`, `ContractCompatibility.cs`, `ContractSnapshots/v1.json`; routes in `tests/Yello.Tests.Isolation/RouteSnapshot.cs`. Parts today: routes, responses, inputs, vocabularies (`AssignableRoles`, `LabelColours`, `ListSorts`), limits (20 entries, no `Idempotency.MaxKeyLength`), frames, inputShapes. No headers, no problem types. | Q4's additions. `InputShapes` was added as an optional record member in 8.2's review; follow that pattern. |
| Problem types | `Yello.Contracts/ProblemTypes.cs` (`RateLimited` at `:147`); `RefusalBoundaryGateTests.cs:792` asserts its URI. | Reuse. No new type. |
| Operations record | `docs/operations.md` sections 2 (cost) and 12 (versions); `tests/Yello.Tests.Architecture/OperationsRecordTests*.cs`. | A new section for consumers; extend the test. |
| Deployment shape | `infra/modules/containers.bicep:148-149`: `minReplicas` 0, **`maxReplicas: 1`**. | An in-memory limiter is exact with one replica. Say so in the spine note: scaling out multiplies the effective limit. |

## Dev Notes

### Dominant finding: the limiter is small; the work is in the edges it exposes

- The per-Token limit is perhaps fifty lines: one more partition in the `GlobalLimiter` the Host already has, keyed by
  a claim that already exists. FR-38 AC1 and AC2 are mostly a configuration and two wire cases.
- What makes the story real is what the limit changes around it:
  - **Every wire suite** would start meeting `429` on Token traffic (the parity sweep, the isolation rows, the envelope
    load's `board-token` and `edit-token` classes) unless `HostProcess` raises the limit (trap T1).
  - **The single `OnRejected` and `GlobalLimiter` slots** belong to the credential limit today. A careless second
    `AddRateLimiter` call or a replaced `GlobalLimiter` silently removes the credential concurrency limit, and its tests
    may still pass on a lightly loaded machine (trap T2).
  - **The log line** per refusal is now drivable by any Token holder in a loop (`:479`).
  - **"Never applies a write twice"** has three open holes in the ledger, all on the keyed path (`:507`/`:510`, `:701`,
    `:1454`). They are small and well located.
- The idempotency mechanism itself is sound and must not be redesigned: lookup, replay, `422`, `409`, record in the
  effect's transaction, commit after the endpoint without the request's token.

### Contradictions and readings found (recorded; resolve only as stated)

- **C1. "Partitioned per Token, so one Space's consumption cannot exhaust another's."** A per-Token partition keeps
  Spaces apart only in the sense that no Token can spend another's allowance. With no count bound on Tokens (`:404`), one
  Account can mint many Tokens and multiply its allowance, and that can still load the single replica. FR-38 asks for the
  per-Token partition, and the AC is met by it. The amplification is recorded (Q8) and goes to Lee with `:404`.
- **C2. "Every state-changing endpoint accepts an `Idempotency-Key`"** reads, in an API story, as every state-changing
  endpoint **the API reaches**: every Token-admitting route, all Space-scoped, all through the pipeline step. Session-only
  Account-scoped writes (sign-out, register, sign-in, Account deletion, Token revoke, invitation acceptance) are outside
  FR-38's surface. Space creation has its own Account-scoped key. AC4's gate is written to the API reading. Record it in
  the spine note.
- **C3. Space deletion's replay answers `404`, not the original `204`** (AD-18's 3.3 variance). It is already a recorded
  variance, applies nothing twice, and stays. AC4's gate names it as the one exception.
- **C4. "A distinct, documented refusal."** The credential limit already answers `429 rate-limited`. "Distinct" is read
  as distinct from every other refusal a client can meet (its own status and type), not distinct from the credential
  limit's refusal. The same `type` for both limits is the reading (Q3).
- **C5. The test design's P-9 says "Values unknown"**, and the entry criteria require the values chosen before 8.3
  asserts anything. Q1 chooses them as a reversible, recorded decision. Lee may change the default by configuration
  without a code change.

### Open questions

Each has a recommended decision. The dev phase decides them as reversible, recorded decisions in the Completion Notes,
and does not wait for answers.

1. **Q1. The FR-38 values and algorithm.** Options: (a) fixed window, **120 requests per minute per Token**, no queue
   (`QueueLimit = 0`), configurable as `RateLimiting:TokenPermitsPerWindow`, window fixed at one minute as a constant;
   (b) token bucket (burst 60, refill 2 per second); (c) sliding window of 6 segments. **Recommended: (a).** It is the
   shape the credential limit already uses (one pattern to read and test), `FixedWindowRateLimiter` provides
   `MetadataName.RetryAfter`, and a one-minute window keeps `Retry-After` at most 60 seconds. 120 a minute is two
   requests a second sustained: generous for a script, and a hard ceiling on what one Token can make the single replica
   do. A script paging a 5,000-Task Board meets the limit and waits under a minute, which is what `Retry-After` is for.
   Record that the value is a starting point chosen without traffic evidence (C5).
2. **Q2. Where the limiter is attached.** Options: (a) a second partitioned limiter chained into `GlobalLimiter`
   (`PartitionedRateLimiter.CreateChained`), keyed by the Token id when the principal is a Token and `GetNoLimiter`
   otherwise; (b) a named policy attached to every Token-admitting endpoint by the route group. **Recommended: (a).** It
   covers a route added later because of what it is (the rule the route group, anti-forgery and Space resolution all
   follow), needs no endpoint metadata, and cannot be forgotten on a new route. The existing credential concurrency
   limiter becomes the other member of the chain, unchanged. Endpoint policies still run after the global chain, so the
   credential named policy is unaffected.
3. **Q3. The refusal body and headers.** Options: (a) reuse `urn:yello:problem:rate-limited`, the same body and
   `Retry-After` as the credential limit, nothing else; (b) also emit the IETF `RateLimit` / `RateLimit-Policy` fields.
   **Recommended: (a).** The IETF fields are still an Internet-Draft. Adding them later is growth and stays legal.
4. **Q4. How the `429` and its header enter the `v1` snapshot.** Options: (a) a `problemTypes` vocabulary, the key
   length in `limits`, and a `headers` part (request headers read, response headers promised), each from constants;
   (b) the `problemTypes` vocabulary only; (c) nothing, because `rate-limited` already exists. **Recommended: (a).** (c)
   leaves the `429`'s type and `Retry-After` unlocked: removing either would pass the build, which is the failure 8.2's
   snapshot exists to prevent. (b) locks the type but not the header a client must read. A header catalogue in
   `Yello.Contracts` also gives the snapshot a source that is not a copied string.
5. **Q5. Throttling the refusal line, and the alert threshold.** Options: (a) at most one `RateLimitRefused` line per
   partition per window, alert at **more than 5 lines in 15 minutes**; (b) one line per refusal, alert unchanged; (c)
   alert on a metric instead of a log (needs an OpenTelemetry exporter, which is a new package). **Recommended: (a).**
   A line then means "one partition was refused at least once in one window", so the count measures how many callers
   hit a limit and for how long, not how hard they pushed. Six such partition-windows in 15 minutes is a real signal; a
   person mistyping a password until the credential limit trips once is one line. (b) keeps `:479` open, now drivable by
   any Token. (c) needs Lee's approval for a package.
6. **Q6. Same-key creation at the bound.** Options: (a) repeat the key lookup after the bound count when a key is present
   (the ledger's own fix), in both the Space-scoped creation bound and Space creation; (b) take a lock on the key before
   the count. **Recommended: (a).** It is local to the pipeline, adds one indexed read only on keyed creations, and needs
   no new lock order. (b) adds a lock that every keyed write would take.
7. **Q7. A keyed request whose body cannot be read.** Options: (a) the fingerprint catches `BadHttpRequestException`,
   the pipeline drops the key (records nothing) and lets the endpoint answer its own `400`, as without a key; (b) the
   pipeline answers a `400` of its own. **Recommended: (a)**, because it keeps 8.1's rule that an unreadable body is the
   route's own `400`. **Verify** that the endpoint's reader meets the exception again after the fingerprint consumed part
   of the buffered body (it should, because Kestrel's body reader stays faulted). If it does not, choose (b) with the
   existing type a reader uses for an unreadable body on that route family, and record it. In (a), a state-changing
   route that reads no body could still succeed unkeyed. Check the body-less Token routes (deletes, decline, acceptance):
   a second attempt finds the effect already applied (`404` or `409`), so nothing is applied twice. Record the check.
8. **Q8. Many Tokens for one Space.** Options: (a) per Token only, as FR-38 says; record the amplification and leave a
   count bound or a per-Space ceiling to Lee with `:404`; (b) add a per-Space ceiling over all of a Space's Tokens
   (partitioned by the bound Space id claim). **Recommended: (a).** (b) is a new product limit with no requirement
   behind it, and it lets one noisy Token starve its siblings in the same Space.
9. **Q9. Should `409 idempotency-key-in-flight` carry `Retry-After`?** Options: (a) no, document that the client retries
   the same key later; (b) `Retry-After: 1`. **Recommended: (a).** It keeps this story's contract growth to what FR-38
   requires. (b) stays legal later as growth.
10. **Q10. Where the refusal is documented.** Options: (a) a new section in `docs/operations.md` after section 12, "API
    rate limits and retries" (limit, window, `429` body, `Retry-After`, `Idempotency-Key`: 255 characters, 24-hour
    retention, replay, `422` reused, `409` in flight, cut-short body `400`, the Space deletion variance), held to the code
    by `OperationsRecordTests`; (b) a new consumer document. **Recommended: (a)**, the place 8.2 chose for the version
    policy, already read by a test.

### Architecture compliance (must)

- **AR-3 / A-12:** the limiter and every idempotency change live in the pipeline (`Yello.Host`), never in a slice.
  `Yello.Application` gains nothing from this story except, if Q6 needs it, a port method on an existing store
  interface.
- **AD-1:** the limiter reads the principal the authentication handler built from the Token row on this request. It
  never reads a Role and never decides authorisation.
- **AD-3:** a `429` is not a boundary refusal. It writes no `AccessRefusal`, and it is answered the same way for a Token
  bound to the route's Space and a Token bound to another Space (both are counted before resolution). Do not move the
  limiter after resolution: a limiter that answered differently for a foreign Space would be an oracle.
- **AR-34 / NFR-6:** no bearer value, Token id, Space id or address in any log line, limiter key that reaches a log, or
  response.
- **AD-10:** no timer touches the database. The fixed window's replenishment timer is in-process only. The throttle's
  pruning must not start a timer that wakes anything else; prune on write.
- **AD-19 / 8.2:** every contract addition is growth, through the generator, with the additive re-baseline.
- **8.1 trap:** never register `AddProblemDetails` (it adds `traceId` to every problem and breaks byte-identical bodies).
  Answer with `Results.Problem(...)` as `RefuseAsync` does.
- **No test-only production switch.** The limit is lowered for a test through configuration, as the credential limit is.

### Traps

- **T1. Every wire suite must be raised out of the way.** `HostProcess.CreateStartInfo` is the one place every
  container-backed suite starts a Host: Slices through `HostPool`, and Isolation, Revocation and the Client suite's
  `RealHostFixture` through `RunningHost.StartAsync` (`tests/Yello.Tests.Shared/RunningHost.cs:121-137`). Without the raise, the parity sweep, the
  isolation rows on the Token surface and the envelope load's Token classes start failing on `429`, and the failures
  look like flakiness. Add the raise **in the same change** as the limiter.
- **T2. One `GlobalLimiter`, one `OnRejected`.** Assigning a new `GlobalLimiter` replaces the credential concurrency
  limiter, and the concurrency tests may pass anyway on a quiet machine. Chain them. Keep
  `SessionEndpointTests.Sign_in_past_the_limit_is_refused_with_429_alike_for_a_known_and_an_unknown_address` and the
  `ForwardedHeadersTests` rate-limit cases green, unchanged.
- **T3. The limiter runs before the route group's filters**, so `HttpContext.User` is already the Token principal
  (authentication ran first) but nothing about the Space has been read. Do not read the route's `spaceId` in the
  partition: the partition is the Token, and reading the Space there would bring Space semantics into the limiter.
- **T4. `Retry-After` from the lease.** `MetadataName.RetryAfter` is present on fixed-window leases. Round up to whole
  seconds and never answer `0` (`CredentialHashingRateLimit.cs:188-189` does this already; share it).
- **T5. The two-Token replay depends on the key namespace being (Space, Account).** If the dev phase finds the namespace
  includes the Token, the AC3 technique changes; re-read `IdempotencyStore.FindAsync` before writing the case.
- **T6. Race tests wait on locks, never on time** (`LCK_M_%` in `sys.dm_os_waiting_tasks` or
  `sys.dm_exec_requests`, as `tests/Yello.Tests.Slices/Boards/BoardPagingTests.CrossSpaceLocks.cs` and
  `Lists/ListPagingTests.cs` do). A bounded poll with a clear
  failure message is fine; a fixed `Task.Delay` is not.
- **T7. The fixed window's timer.** A case that lowers the limit must not depend on where in the window it starts:
  assert `Retry-After` within `1..60`, never an exact number.
- **T8. Plants are restored from saved content in a `finally`**, never with `git checkout`, `git restore` or
  `git reset`. Run every plant and record its output.
- **T9. `--no-build` runs stale binaries.** Rebuild after every change. A leftover `Yello.Host.exe` locks the build
  (`Get-Process Yello.Host`).
- **T10. Analyzers** (S3776, S1541, S109, S1200) refused large methods in 8.1 and 8.2. Keep the new code split:
  partition, refusal, log throttle and settings each small. `ActiveSpaceResolution` is already split into partials to
  stay under S1200; the Q6 change may need the same.
- **T11. Snapshot stability.** The new parts are sorted by ordinal comparison and hold nothing machine-specific, like
  every other part.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| Partition function: Token id for a Token; no limiter for Session, anonymous, no-claim | Slices (no DB, beside `RateLimitPartitionTests`) | UNIT | P1 | FR-38, AD-18 |
| Over the limit: `429`, `rate-limited`, `Retry-After` 1..60; no row, no refusal record | Slices (existing class, new partial) | INT | P1 | FR-38, AD-18, NFR-5, P-9 |
| Another Space's Token, a second Token of one Account, and the Session are served while one Token is limited | Slices (same partial) | INT | P1 | FR-38, P-9, AR-25 |
| Refused write then retried with the same key applies once (two-Token replay; new key) | Slices (same partial) | INT | P0 | FR-38, AD-18, P-10 |
| Every Token-admitting state-changing endpoint is Space-scoped (one variance), planted | Isolation (no DB) | ARCH | P0 | AR-25, AD-18 |
| Same-key concurrent creation at `limit - 1`: replay, not `bound-reached` (Space-scoped and Space creation) | Slices (existing classes) | INT | P1 | AD-18, NFR-5 |
| Losing first use rolls its rows back (`409 in-flight`) | Slices (existing class) | INT | P1 | AD-18 |
| Keyed cut-short body answers the route's `400`, records nothing | Slices (no DB, `UnreadableBodyTests`) | INT | P1 | NFR-5, AD-18 |
| Timed-out keyed write retried: exactly one row | Slices (existing idempotency class) | INT | P0 | NFR-5, AD-18, P-10 |
| One throttled `RateLimitRefused` line per partition-window naming the limit; no secret in any line | Slices (wire) + pure throttle test | INT / UNIT | P1 | AR-39, AR-34 |
| Credential limit `429` unchanged | Slices (existing cases, unchanged) | INT | P1 | AR-25 |
| `problemTypes`, `headers`, key length in the snapshot; compatibility pairs; three plants | Architecture | ARCH / UNIT | P0 | FR-37, AD-19, FR-38 |
| Operations record numbers equal the constants | Architecture | ARCH | P1 | FR-38, AR-39 |

- **Memory budget (CLAUDE.md).** **No new container-backed class.** Every database case is a partial of an existing
  class on `MigratedDatabaseFixture` / `HostPool`. A case with lowered settings starts its own pooled Host process,
  but no new SQL Server. No `SqlServerContainerFixture`, no new engine (`ContainerTopologyGateTests`).
- **Timing.** No case measures time or waits for a window. If one is added after all, it goes in a
  `DisableParallelization` collection and the reason is recorded.
- **Never run two `dotnet test` processes at once.** Always pass `--max-parallel-test-modules 1` to a full run, in the
  background.

### Previous story intelligence (8.1, 8.2)

- **8.1:** the API and the browser traverse the identical pipeline after establishing `AccountId` and `SpaceId`
  (AD-4). Every refusal is a typed problem; the parity sweep (`SurfaceParityTests`) compares both surfaces route by
  route. 8.1 also introduced `UnexpectedFailure` (the `500` problem) and the unreadable-body `400` rule
  (`UnreadableBodyTests`). Its review found the `AddProblemDetails` `traceId` trap, and a gate that missed one shape let a
  plant through.
- **8.2:** `v1` is published. Every route derives from `ApiVersions`; the snapshot locks routes, responses, input,
  vocabularies, limits and frames; the compatibility rule fails removal, rename, retype and narrowing; growth must be
  re-baselined in the change that makes it. 8.2's "Not in scope" left rate limiting, `Retry-After` and
  `Idempotency-Key` to this story, naming the same eleven ledger entries plus `:1454` (`8-2…md:49-50`, `:387-388`).
- **8.2's review** added `InputShapes` as an optional snapshot member and compared client-sent frames as input. Follow
  the same pattern for the new parts: optional members on `ContractSnapshot`, one compatibility pair per shape.
- **Both stories:** comments without story or AC ids; plants restored in `finally`; Architecture whole, other suites
  filtered, one full run at the end.

### Git intelligence

- `1d9e2b1` (8.2 review): client-sent frames compared as input; `inputShapes`; Account input limits added.
- `d144238` (8.2 develop): `ApiVersions`, `ApiDeprecation` (pipeline middleware driven by the catalogue, the pattern
  for anything set once per response), the snapshot generator and `v1.json`, `OperationsRecordTests.Versions.cs`.
- `4d2f13f` (8.1 review): every body reader catches `BadHttpRequestException`; `UnreadableBodyTests`. This is the
  rule Q7 extends to the keyed path.
- No rate-limiting code has changed since story 1.6 (`CredentialHashingRateLimit`) and 1.10 (its partition behind a
  proxy).

### Latest technical specifics (.NET 10, shared framework; verify against the installed SDK)

- `Microsoft.AspNetCore.RateLimiting` (`AddRateLimiter`, `UseRateLimiter`, `RateLimiterOptions`) and
  `System.Threading.RateLimiting` are in the shared framework. No package; `PackageVersionPinTests` is untouched.
- `RateLimiterOptions.GlobalLimiter` runs for every request before any endpoint policy.
  `PartitionedRateLimiter.CreateChained(params PartitionedRateLimiter<HttpContext>[])` (since .NET 8) combines several
  global limiters; a request must acquire from each, and the first refusal decides.
- `RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit, Window,
  QueueLimit = 0, AutoReplenishment = true })`; `GetNoLimiter` for requests that are not counted.
- `OnRejectedContext.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan)` gives the time to the next window on
  fixed-window, sliding-window and token-bucket leases (not on concurrency leases, which is why `RefuseAsync` falls back
  to one second).
- `UseRateLimiter` must come after routing (implicit in `WebApplication`) for endpoint policies to be visible, and after
  `UseAuthentication` for the principal to be visible. `Program.cs:434-438` already has this order.
- The IETF `RateLimit` header fields (`draft-ietf-httpapi-ratelimit-headers`) are not an RFC yet (Q3).

### Project Structure Notes

- **New (Host):** `Yello.Host/ApiTokens/TokenRateLimit.cs` (or a name the dev phase prefers); possibly
  `Yello.Host/RateLimitRefusal.cs` (shared `429` and throttled log). **Update:** `Program.cs` (one `AddRateLimiter`, the
  startup log lines), `Sessions/CredentialHashingRateLimit.cs` (shared refusal), `RateLimitLog.cs`,
  `ApiTokens/ApiTokenPrincipal.cs`, `Spaces/IdempotentResponses.cs`, `Spaces/ActiveSpaceResolution.cs` and/or
  `ActiveSpaceResolution.Bound.cs`, `ActiveSpaceResolution.Creation.cs`.
- **New (Contracts):** a header-name catalogue if one is needed for the snapshot (Q4). Nothing else.
- **Update (infra):** `infra/modules/monitoring.bicep`.
- **Update (tests):** `tests/Yello.Tests.Shared/HostProcess.cs`; new partials of existing Slices classes; extensions of
  `UnreadableBodyTests`, `RateLimitPartitionTests`, `IsolationCaseListTests`, `ContractSnapshot*`,
  `ContractCompatibility*`, `OperationsRecordTests*`; `ContractSnapshots/v1.json` via the re-baseline only.
- **Update (docs):** `docs/operations.md`, `tests/TESTING-CONVENTIONS.md`, the spine note, `deferred-work.md`.
- Project references stay inside the ring rule (`tests/Yello.Tests.Architecture/AllowedReferenceEdges.cs`). No new
  project, no new package.

### References

- `_bmad-output/planning-artifacts/epics.md:2832-2866` (Story 8.3), `:213` (AR-25), `:227` (AR-39), `:396` (coverage).
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:628-635` (FR-38), `:716-720` (NFR-5),
  `:722-726` (NFR-6).
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:224-229` (AD-18),
  `:231-236` (AD-19), `:355` (Operations), `:46` (pipeline rule).
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md:277`, `:539`.
- `_bmad-output/specs/spec-yello/acceptance-criteria.md:373-377` (CAP-38).
- `_bmad-output/test-artifacts/test-design-qa.md:121`, `:233`, `:314`, `:363`, `:375`, `:430`, `:500`;
  `test-design-architecture.md:599`.
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:282`, `:517` (FR-38 coverage).
- `_bmad-output/planning-artifacts/sprint-change-proposal-2026-09-13.md`: nothing specific to FR-38 (searched).
- `_bmad-output/implementation-artifacts/deferred-work.md` (line numbers in the ledger table, as of `1d9e2b1`).
- `_bmad-output/implementation-artifacts/8-1-read-and-write-projects-and-tasks-over-the-api.md`,
  `8-2-version-the-api-and-deprecate-predictably.md`.
- `tests/TESTING-CONVENTIONS.md` ("API parity" `:1138`, "The contract snapshot" `:1184-1238`, "The shared container"
  `:623`).
- Code: `Yello.Host/Program.cs`, `Yello.Host/Sessions/CredentialHashingRateLimit.cs`, `Yello.Host/RateLimitLog.cs`,
  `Yello.Host/ApiTokens/ApiTokenPrincipal.cs`, `Yello.Host/ApiTokens/ApiTokenAuthenticationHandler.cs`,
  `Yello.Host/Spaces/IdempotentResponses.cs`, `Yello.Host/Spaces/ActiveSpaceResolution*.cs`,
  `Yello.Contracts/Idempotency.cs`, `Yello.Contracts/ProblemTypes.cs`, `infra/modules/monitoring.bicep`,
  `infra/modules/containers.bicep`, `tests/Yello.Tests.Shared/HostProcess.cs`.

### ATDD artifacts - red-phase scaffolds already in the tree

- **Checklist:** `_bmad-output/test-artifacts/atdd-checklist-8-3-rate-limit-per-token-without-duplicating-writes.md`.
  It lists the open-question dependencies, every placeholder and assumed name, and the schema constraints checked.
- **Scaffolds** (each count is the reported methods; a skipped theory reports once):

  | File | Cases | ACs | Today |
  |---|---|---|---|
  | `tests/Yello.Tests.Slices/Deployment/TokenRateLimitTests.cs` (new, no DB) | 6 | AC1, AC2, AC6, AC7 | 6 skipped |
  | `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RateLimit.cs` | 7 | AC1, AC2, AC3, AC6, AC7 | 1 green, 6 skipped |
  | `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RetryRaces.cs` | 2 | AC4, AC5 | 1 green, 1 skipped |
  | `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CreateSpaceRetry.cs` | 2 | AC4 | 1 green, 1 skipped |
  | `tests/Yello.Tests.Slices/Tasks/UnreadableBodyTests.cs` (3 added) | 3 | AC5 | 1 green, 2 skipped |
  | `tests/Yello.Tests.Isolation/IsolationCaseListTests.Idempotency.cs` (no DB) | 7 (gate 1, oracle 6) | AC4 | 7 green |
  | `tests/Yello.Tests.Architecture/ContractCompatibilityTests.RateLimits.cs` | 6 (4 rows, 2 skipped theories) | AC8 | 4 green, 2 skipped |
  | `tests/Yello.Tests.Architecture/ContractSnapshotTests.RateLimits.cs` | 4 | AC8 | 4 skipped |
  | `tests/Yello.Tests.Architecture/OperationsRecordTests.RateLimits.cs` | 1 | AC1, AC6, AC10 | 1 skipped |

  Supporting code:
  - `tests/Yello.Tests.Slices/Deployment/TokenRateLimitStandIns.cs`: throwing stand-ins for the product members, a test clock and the names.
  - `ContractSnapshot.cs`: an optional `Headers` member and `SnapshotHeader`.
  - `ContractSnapshotTests` and `ContractCompatibilityTests` are now `partial`.
- **Green today (standing gates):**
  - a bearer that matches no Token is `401` past the limit, never `429`;
  - an abandoned keyed create, retried, is applied exactly once;
  - a creation that loses its key below the bound rolls back its Space, Membership and Statuses (ledger `:701`);
  - a readable keyed body keeps its fingerprint and its content;
  - the Isolation idempotency coverage gate and its oracle;
  - the problem-type and key-length compatibility rows.
- **Q6 placement.** The repeated key lookup goes on the bound-refusal path only. If it is repeated after every count,
  the loser below the bound replays, so the rollback case and
  `A_concurrent_first_use_of_one_key_is_applied_once_and_the_loser_answered_409` turn red.
- **Activation order** (the riskiest assumption first):
  1. `ProjectEndpointTests.Two_first_uses_of_one_key_at_one_below_the_bound_both_answer_the_one_creation`, then its
     Space twin. Keep the two below-the-bound gates green.
  2. `TokenRateLimitTests`: the partition and setting cases.
  3. `A_Token_over_its_limit_...`, with the `HostProcess` raise (T1).
  4. `One_Tokens_limit_leaves_...`, then the two AC3 retries.
  5. The throttle facts and the log cases.
  6. The `UnreadableBodyTests` keyed cases.
  7. `ContractCompatibilityTests.RateLimits` header rows, then `ContractSnapshotTests.RateLimits`, then the re-baseline
     and the plants.
  8. `OperationsRecordTests.RateLimits`.
- Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected
  and the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (claude-opus-5-5), unattended dev-story phase.

### Debug Log References

- **Activation order and red evidence.**
  - Step 1 (Q6): `ProjectEndpointTests.Two_first_uses_of_one_key_at_one_below_the_bound_both_answer_the_one_creation`
    and `ActiveSpaceEndpointTests.Two_first_uses_of_one_creation_key_at_49_both_answer_the_one_Space` were activated
    first and failed for the stated reason (`409 bound-reached`, `projects-per-space` / `spaces-per-account`). After the
    repeated lookup on the refusal path, both passed, and the below-the-bound gates
    (`A_concurrent_first_use_of_one_key_is_applied_once_and_the_loser_answered_409`,
    `A_creation_that_loses_its_key_below_the_bound_rolls_back_its_Space_Membership_and_Statuses`) stayed green.
  - `TokenRateLimitTests` were red by construction (every stand-in threw `NotSupportedException`); they were pointed at
    the product members and passed (15 cases).
  - The remaining scaffolds (the wire cases in `ProjectEndpointTests.RateLimit.cs`, the keyed `UnreadableBodyTests`, the
    header compatibility rows, `ContractSnapshotTests.RateLimits`, `OperationsRecordTests.RateLimits`) were un-skipped
    after the production code they exercise was written, so their red was not re-observed in this phase; each skip
    reason named the missing behaviour, and the committed-snapshot fact was seen red until the re-baseline ran.
- **Scaffolds corrected, and why.**
  - `ProjectEndpointTests.One_Tokens_limit_leaves_another_Spaces_Token_a_sibling_Token_and_the_Session_served` asserted
    that no Space id appears anywhere in the Host log. Space resolution already logs the Space id on every served request
    (`SpaceLog.SpaceResolved`), so the case failed on pre-existing lines unrelated to the limiter. Corrected: no bearer
    value and no Token id anywhere in the log; the Space ids are held out of the refusal line only (AC6's wording).
  - `TokenRateLimitStandIns.cs` deleted. Its members were replaced by the product's (`ApiTokenPrincipal.TokenIdOf`,
    `TokenRateLimit.PartitionOf` / `ReadPermitsSetting` / `DefaultPermitsPerWindow` / `Window` / `LimitName`,
    `CredentialHashingRateLimit.PolicyName`, `RefusalLogThrottle` in place of `IRefusalLogThrottle`); the environment
    names are derived from the product's configuration keys; `ManualTimeProvider` moved to its own file.
  - `ProjectEndpointTests.A_keyed_create_abandoned_while_held_and_retried_is_applied_exactly_once` gained a line that
    reads the row count once no request is blocked and writes which outcome happened to the test output.
  - The existing gate `RefusalBoundaryGateTests.Only_the_establishment_the_Token_scheme_and_anti_forgery_read_the_Token_principal`
    (not a scaffold) now admits `TokenRateLimit`, the limiter's partition, as a reader of the Token principal.
- **AC5 timed-out retry, which outcome happened:** the abandoned create **rolled back** (the request's cancellation
  reached the blocked SQL command), so the retry was a first use: `201`, one row.
- **Q7 verification:** after `FingerprintAsync` gave up on a cut-short body, every Task body reader and the shared
  reader met Kestrel's exception again after the buffered bytes and answered its own `400` / read "no body" (13
  `UnreadableBodyTests` cases green), so option (a) holds and (b) was not needed.
- **Plants (AC8), each restored from saved content in a `finally`** (script in the session scratchpad; `git status`
  showed the Contracts files unchanged afterwards):
  - `ProblemTypes.RateLimited`'s URI replaced (`urn:yello:problem:too-many-requests`):
    `Every_served_versions_committed_snapshot_is_compatible_with_the_code` failed with
    `Narrowed: vocabulary ProblemTypes no longer accepts urn:yello:problem:rate-limited`. A literal deletion of a member
    cannot compile (every member is referenced), and turning it into a `const` is refused by analyzer S2339, so the
    URI replacement is the plant that reaches the gate.
  - `Retry-After` dropped from `ApiHeaders.Promised`: `Removed: response header Retry-After is no longer promised`
    (and the header-catalogue fact failed).
  - `Idempotency.MaxKeyLength` lowered to 128: `Narrowed: limit Idempotency.MaxKeyLength was 255 and is now 128`.
- **Re-baseline:** Architecture `*ContractSnapshotTests` then Isolation `*_is_in_its_snapshot` with
  `YELLO_CONTRACT_SNAPSHOT=update`. `v1.json`: 109 insertions, 0 deletions (the `ProblemTypes` vocabulary,
  `Idempotency.MaxKeyLength`, the `headers` part). No break reported.
- **Verification runs.** Architecture whole: 737/737. Isolation `*IsolationCaseListTests`: 65/65; `*SurfaceParityTests`: 9/9 (no `429` met). Slices touched classes (`ProjectEndpointTests`, `ActiveSpaceEndpointTests`, `UnreadableBodyTests`, `RateLimitPartitionTests`, `TokenRateLimitTests`, `SessionEndpointTests`, `ForwardedHeadersTests`): 681 passed, 2 skipped (pre-existing scale skips). Client `*RealHostBrowserTests` + `*BootSmokeTests`: 11/11. One full run (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`): 3498 total, 3485 passed, 0 failed, 13 skipped (all pre-existing Nightly/Weekly/bundle skips), log `artifacts/test-runs/8-3-rate-limit-per-token-without-duplicating-writes-develop.log`.
- **Bicep:** `az bicep build` and `az bicep lint` on `infra/modules/monitoring.bicep` with Bicep CLI 0.45.15: zero
  findings. Not deployed.
- **Analyzer:** S3218 refused a nested `AnswerFromRecordAsync` shadowing the outer one; renamed
  `AnswerFromAccountRecordAsync`.

### Completion Notes List

- Ultimate context engine analysis completed - comprehensive developer guide created.
- **Implemented.** A per-Token fixed-window limit (`Yello.Host/ApiTokens/TokenRateLimit.cs`) chained into the one
  global limiter after the credential concurrency limit, which with its named policy is unchanged. One shared refusal
  (`Yello.Host/RateLimitRefusal.cs`) answers both limits with the same `429` body and `Retry-After`, and writes the
  `RateLimitRefused` line naming the limit, throttled per partition per window (`Yello.Host/RefusalLogThrottle.cs`,
  injected `TimeProvider`, pruned on write). Startup logs the resolved Token limit (EventId 1062) and reports an
  unusable value. `HostProcess` raises `RateLimiting__TokenPermitsPerWindow` for every wire suite. The idempotency step
  repeats the key lookup when a creation bound refuses a keyed request (Space-scoped and Space creation), and a keyed
  cut-short body drops the key so the route answers its own `400`. `Yello.Contracts/ApiHeaders.cs` catalogues the
  headers read and promised; the snapshot generator writes `ProblemTypes`, `Idempotency.MaxKeyLength` and `headers`,
  and the compatibility rule covers headers. Alert threshold and display name changed in `monitoring.bicep`. Records:
  spine note, `TESTING-CONVENTIONS.md` section and parity note, `docs/operations.md` section 13, ledger notes.
- **Decisions (reversible; each line can be cut).**
  - Q1 (a): fixed window, 120 requests per minute per Token, no queue, `RateLimiting:TokenPermitsPerWindow`, window a
    constant. A starting point without traffic evidence; configuration changes it without a release.
  - Q2 (a): chained into `GlobalLimiter` with `PartitionedRateLimiter.CreateChained`; a route added later is counted
    with nothing to declare.
  - Q3 (a): the credential limit's body and `Retry-After`, byte-identical; no IETF `RateLimit` fields (still a draft;
    adding them later is growth).
  - Q4 (a): `ProblemTypes` vocabulary, `Idempotency.MaxKeyLength` limit and a `headers` part, all from constants
    (`ApiHeaders` is the new catalogue). A dropped problem type and a lower key length are Narrowed, a dropped response
    header Removed, a request header no longer read Narrowed.
  - Q5 (a): one line per partition per one-minute window; alert at more than 5 lines in 15 minutes.
  - Q6 (a): repeat the lookup after the bound count, on the refusal path only (repeated after every count, the loser
    below the bound would replay and the rollback could not be driven).
  - Q7 (a): the fingerprint returns `null` for an unreadable body, the key is dropped, the route answers its `400`.
    Body-less Token routes (deletes, decline, acceptance) read no body, so a cut-short body there runs unkeyed; a second
    attempt finds the effect already applied (`404` or `409`), so nothing is applied twice. Checked by reasoning, not by
    a test.
  - Q8 (a): per Token only; the amplification by many Tokens is noted on the Token-count entry owned by Lee.
  - Q9 (a): no `Retry-After` on `409 idempotency-key-in-flight`; documented as "retry the same key later".
  - Q10 (a): `docs/operations.md` section 13 "API rate limits and retries", held to the code by
    `OperationsRecordTests.RateLimits`.
- **No timing test was added**, so no `DisableParallelization` collection was needed.
- **Ledger.** Closed `:398`, `:479`, `:507`/`:510`, `:701`, `:1454` and the `ProblemTypes` half of `:1466`; accepted
  `:368`; re-owned `:333`, `:415`, `:488`, `:1432`, `:1451`, `:1459`, `:1463`, `:1467`, `:1468`, `:1476`, `:1481` and
  the enum half of `:1466` to epic-8-retrospective; `:404` to Lee; `:890` to Lee / PM. No new entry was needed.

### File List

New:
- `Yello.Contracts/ApiHeaders.cs`
- `Yello.Host/ApiTokens/TokenRateLimit.cs`
- `Yello.Host/RateLimitRefusal.cs`
- `Yello.Host/RefusalLogThrottle.cs`
- `tests/Yello.Tests.Slices/Deployment/ManualTimeProvider.cs`

Modified:
- `Yello.Host/ApiDeprecation.cs`
- `Yello.Host/ApiTokens/ApiTokenPrincipal.cs`
- `Yello.Host/Program.cs`
- `Yello.Host/RateLimitLog.cs`
- `Yello.Host/Sessions/CredentialHashingRateLimit.cs`
- `Yello.Host/Spaces/ActiveSpaceResolution.cs`
- `Yello.Host/Spaces/ActiveSpaceResolution.Creation.cs`
- `Yello.Host/Spaces/ActiveSpaceResolution.Idempotency.cs`
- `Yello.Host/Spaces/IdempotentResponses.cs`
- `infra/modules/monitoring.bicep`
- `docs/operations.md`
- `tests/TESTING-CONVENTIONS.md`
- `tests/Yello.Tests.Shared/HostProcess.cs`
- `tests/Yello.Tests.Architecture/ContractCompatibility.cs`
- `tests/Yello.Tests.Architecture/ContractCompatibilityTests.RateLimits.cs`
- `tests/Yello.Tests.Architecture/ContractInputs.cs`
- `tests/Yello.Tests.Architecture/ContractSnapshots.cs`
- `tests/Yello.Tests.Architecture/ContractSnapshotTests.RateLimits.cs`
- `tests/Yello.Tests.Architecture/ContractSnapshots/v1.json` (generated by the re-baseline)
- `tests/Yello.Tests.Architecture/OperationsRecordTests.RateLimits.cs`
- `tests/Yello.Tests.Architecture/RefusalBoundaryGateTests.cs`
- `tests/Yello.Tests.Slices/Deployment/TokenRateLimitTests.cs`
- `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RateLimit.cs`
- `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.RetryRaces.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CreateSpaceRetry.cs`
- `tests/Yello.Tests.Slices/Tasks/UnreadableBodyTests.cs`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md`
- `_bmad-output/implementation-artifacts/deferred-work.md`
- `_bmad-output/implementation-artifacts/sprint-status.yaml`
- `_bmad-output/implementation-artifacts/8-3-rate-limit-per-token-without-duplicating-writes.md`

Deleted:
- `tests/Yello.Tests.Slices/Deployment/TokenRateLimitStandIns.cs`

### Change Log

- 2026-12-13: Story 8.3 developed. Per-Token rate limit chained into the global limiter with one shared, throttled
  refusal; repeated key lookup on a bound refusal; keyed cut-short body answers the route's `400`; `v1` snapshot grows
  by problem types, the key length and headers; alert threshold, operations section, spine note, conventions and ledger
  updated.
- 2026-12-13: Code review. Four patches: the refusal-log throttle sweeps at most once per window; the operations record
  test holds `Retry-After`'s upper bound and the alert threshold; comment ids and stale ATDD remarks removed. Sixteen
  findings deferred (fourteen low, two re-owned to epic-8-retrospective). v1.json regenerated byte-identical; one full
  run including the browser suite: 4220 total, 4202 passed, 0 failed, 18 skipped. Status done.
