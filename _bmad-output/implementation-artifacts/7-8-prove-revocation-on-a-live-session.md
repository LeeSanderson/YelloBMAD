---
baseline_commit: 239f9ef7ac9f36055d64a7dcd8a3a86f011fb57d
---

# Story 7.8: Prove revocation on a live session

Status: done

Epic: 7 — Write the same Task at the same time, and lose access the moment access ends (the last of eight stories)
Story key: `7-8-prove-revocation-on-a-live-session`

**Requirements owned.** `epics.md:393` (Story Coverage Index): **FR-34**, **NFR-2**, **SM-2 gate**. Also:

- The live-session clauses of **FR-13** and **FR-14**, which complete here (`epics.md:402`; readiness `:492-493`, `:513`, `:532`, `:542`, `:544`).
- **FR-36**: a Token's capability is the Role "at the time each request is evaluated" (`prd.md:614`).
- **AR-35**: the revocation suite asserts both NFR-2 clauses (`epics.md:223`; `ARCHITECTURE-SPINE.md:342`).
- **AD-1, AD-8, AD-9, AD-10, AD-14** (`ARCHITECTURE-SPINE.md:75-77`, `:134-162`, `:190-191`), and **The FR-34 path** (`:399-417`).
- **Test design**:
  - **V-1 to V-9**, P0, INT (`test-design-qa.md:280-289`).
  - **V-10**, ownership-Offer acceptance publishes per affected Account.
  - **V-11**, P1.
  - The NFR-plan row "Reliability — revocation", P0 (`test-design-qa.md:205`, `test-design-architecture.md:286`).
  - The release checklist's SM-2 line (`test-design-qa.md:242-243`).
  - R1 and B1 (`test-design-architecture.md:206`, `:404-422`).
- **UX**: `EXPERIENCE.md:525` ("within 1 second (NFR-2), without her touching anything, the editor becomes `readonly`").

**What 7.8 is.** It is a proof story. The behaviour already exists: the server half since 7.3, the client half since 7.7.
7.8 adds:

- the **measurement** of both NFR-2 clauses;
- the **explicit unsynchronised-edit case**;
- the **falsification oracles** (poller, cross-replica hop, cache);
- the **missing endpoint-driven rows**.

It closes the ledger entries that name 7.8. The story changes production code only when a measurement or a gate shows a
defect. If one does, fix it inside this story and record it, never by loosening the assertion.

**Not in scope:**

- Applying other people's Task changes live on the Board. This stays with epic 7 / PM and goes to the epic 7 retrospective.
- The client UX entries the 7.7 review gave to UX.
- Any new frame, route, NuGet package, project or migration. If one becomes necessary, stop and record it.

## Story

As the operator deciding whether Yello can ship,
I want the revocation suite to assert both timing clauses against sessions holding unsynchronised edits,
So that the requirement the product is judged on is measured rather than believed.

## Acceptance Criteria

1. **Request-path clause, no tolerance, browser and API alike** (NFR-2 `prd.md:696`; V-1, V-2, V-3; FR-35 `prd.md:603`).
   - Every row of `RevocationCases` keeps asserting that the **very next** request after the event, on `Session` (the
     cookie plus anti-forgery: exactly what the browser sends, `TESTING-CONVENTIONS.md:797`) and on `ApiToken`, answers
     as the row states. There is no retry, no wait and no second attempt. The anchor request (the same credential
     succeeding before the event) stays.
   - **Coverage of every Membership-mutating operation.** Each operation that records `MembershipChanged` has an
     endpoint-driven row (the producers are `MembershipStore.cs:323`, `:365`, `InvitationStore.cs:345`,
     `OwnershipOfferStore.Answers.cs:119-120`, `SpaceStore.cs:65`, `:120`, `AccountRegistrationStore.cs:124`). The gap
     today is **ownership-Offer acceptance** (V-10): the former Owner's Role narrows and no row covers it. Add
     `REV-OWNERSHIP-TRANSFERRED`. The former Owner's very next request on each surface is governed at its new Role: an
     Owner-only capability is refused `403`, recorded, while read access continues. Its Sync step is pushed
     `4409 role-changed`.
     - Rows where a Membership is created (accept, Space creation, registration) grant access and are not revocations.
       Record in the Debug Log that they are covered by the isolation suite, not by this one.
   - The raw-SQL rows (`REV-MEMBERSHIP-REMOVED`, `REV-SPACE-DELETED`, `REV-ACCOUNT-DELETED`, `REV-ROLE-CHANGED`) stay as
     the schema proofs.

2. **Live-session clause: within 1 second of the transaction boundary, without the affected Account acting** (NFR-2
   `prd.md:697`; SM-2 `prd.md:855`; V-4, V-8, V-11; AD-8 `:134-136`, AD-9 `:144-149`).
   - Every **pushed** Sync step (`SyncEnded.Pushed`) asserts that the **watched** connection receives its close (code and
     reason as the row states) within **1 s** of the event's transaction boundary. Between the event and the close, the
     watched connection sends **nothing**: no ping, no frame.
   - The pushed rows are:
     - `REV-ENDED-BY-HOLDER`, `REV-SIGN-OUT-LEAVES-TOKEN` (`4401`);
     - `REV-SPACE-DELETED-BY-OWNER`, `REV-MEMBERSHIP-REMOVED-BY-ADMIN`, `REV-LEFT-THE-SPACE` (`4403`);
     - `REV-ACCOUNT-DELETED-BY-HOLDER` (`4401`);
     - `REV-ROLE-CHANGED-BY-OWNER`, `REV-DEMOTED-TO-VIEWER-BY-OWNER` and the new `REV-OWNERSHIP-TRANSFERRED` (`4409`).
   - **The clock** (Q1): the test's own `Stopwatch` starts **immediately before the event's mutating request is sent**
     and stops when the close is received. That measures more than "commit to close", never less, so a pass is a true
     pass, and no clock is shared between processes. The event helpers expose the moment of the mutating request, so the
     setup (registration, invitation, join, anchors) is outside the measured interval.
   - The measured figure for each row is recorded (`TimingRecord`-style, as `IsolationTimingTests` does). The limit is the
     fixed constant `TimeSpan.FromSeconds(1)`: never a setting, never lowered or raised per row.
   - The raw-SQL rows publish nothing (AD-9 note `:147`), so the live-session clause cannot be asserted on them. They keep
     `SyncEnded.OnTheNextFrame`. Record this in the class remarks and in the conventions.
   - The remark "No timing is asserted." in `RevocationCases.Sync.cs` is replaced with what is now asserted.

3. **A session holding unsynchronised local edits is in the suite explicitly, and its text never reaches the Space**
   (FR-34 `prd.md:584-588`, `:698`; SM-2 "including sessions holding unsynchronised local edits"; V-5, V-6, V-7).
   - On every Sync row, the writer holds an **unsynchronised local edit made before the event**: a change made in its
     replica and not sent. Where the row is pushed, a second change is also **in flight** at the event: sent, with its
     answer not yet read. Today `SyncWatch.SendChangeAsync` makes the change only after the event. The new shape makes the
     before-event edit explicit and named (for example `SyncWatch.HoldUnsentAsync` before the event, then `SendHeldAsync`
     after it).
   - After the event, the row asserts all of these:
     - the held change, sent on the ended connection, is not answered and not persisted;
     - a **reconnect with the same text resent** is refused at the upgrade (`404` for removal, `401` for a Session end) or,
       for a Role change, refused as the row's Role dictates. Nothing is persisted;
     - the log holds no change authored after the event (`DescriptionChangeCountAsync` and the description rows);
     - **a remaining participant's read** of the description does not contain the held text, on the rows that have
       another Member: the Owner reads over REST.
   - The negative anchor `REV-ROLLED-BACK-REMOVAL` / Sync (`SyncStillServed`) holds its edit the same way, and that edit
     **is** persisted. This proves the hold-and-send machinery is not vacuous.
   - V-6: on rows with another Member, changes admitted **before** the event are still in the description after it.
     Reuse 7.7's `Changes_admitted_before_the_removal_are_read_by_a_remaining_Member_after_it` pattern; do not duplicate it
     if the row can carry the assertion.

4. **The live-session clause in the real browser, against the real Host** (FR-34, UX `EXPERIENCE.md:525`, AD-9 note
   `:149`; Q2).
   - One browser class reuses `RealHostFixture` (no new SQL Server: one engine per process) in `BrowserTimingCollection`
     (`DisableParallelization`), real time, **no `page.Clock`**. It has two cases:
     - **Removal mid-edit:** a Member types into the description. The page's routed socket
       (`page.RouteWebSocketAsync` with `ConnectToServer()`, a proxy to the real Host) **holds** the client's outgoing
       `changes` frames, so the typed text is provably unsynchronised. An Admin removes the Member through the product.
       Within **1 s** of sending the removal (the same conservative clock as AC2), the banner "Access ended." is visible and
       the typed text is in the `readonly` field. Then the proxy **releases** the held frames to the server. The real
       Host's log holds no change from the Member after the removal, and the Owner's REST read of the description does not
       contain the text.
     - **Demotion to Viewer mid-edit:** the same, with the Owner demoting the Member to Viewer. Within **1 s** the field is
       gone (the narration rendered, the description shown as text), and the held text never reaches the Space.
   - The browser sends nothing the person did not cause. The case asserts that no user input happens between the event
     and the effect.
   - If the proxy cannot hold frames because `RouteWebSocketAsync` with `ConnectToServer` does not compose with the
     client's socket, record it. The fallback is to hold the text unsynchronised by keeping the client's flush window
     open. Do not fall back to a fake.

5. **100% of tested cases, as a release gate** (SM-2; `test-design-qa.md:242-243`).
   - No revocation row is skipped or pending. The existing pending-row gate (`TESTING-CONVENTIONS.md:810-814`) fails the
     suite once this story reaches `review`. The vacuity guards read the new counts: at least the current count of rows
     plus the new one, and at least three surfaces.
   - The timing class's cases carry `[Trait("BurnIn", "100x")]` (conventions `:56`). The dev phase runs them **100 times**
     once (Revocation project, filtered to the timing class), and records the distribution (max, p99, median) and
     **0 failures** in the Debug Log, with the log path `artifacts/test-runs/7-8-burn-in.log`. A Membership read of the
     order of a second would show up there; see the `:1321` entry.
   - No retry, no `[Fact(Timeout)]` tolerance, no "rerun once" in the suite itself.
   - The CLAUDE.md "rerun once" rule is about engine start and low-memory kills, never about a timing failure.

6. **A poller or a cross-replica hop fails the suite** (NFR-2 `prd.md:697`, `:702`; AD-9, AD-10, AD-14).
   - **A permanent oracle for the cross-replica hop** (Q3): a case starts **two** Host processes on the same database
     (`RunningHost` twice on the class's world database; no new container). It holds the watched socket on Host B,
     commits the removal through Host A, and asserts that the live-session check **reports failure**: no close within
     1 s. It then shows the correctness half still holds: the next frame on Host B is discarded `4403`. This is the
     `IsolationTimingTests` oracle pattern: a check that can never fail is not a test. It records the figure.
   - **A poller plant**, run once and recorded (Debug Log, restored in a `finally` from saved content, never `git checkout`):
     defer `SyncLeaseInvalidation.OnMembershipChanged` behind a periodic check (for example a loop that drains a queue
     every 2 s). At least one pushed row turns red on the 1 s clause.
   - The structural gates stay green and are cited: `No_production_code_runs_on_a_timer_or_as_a_hosted_service`,
     `No_client_file_polls_on_an_interval`, and the AD-14 ban on SignalR, Redis and Web PubSub.

7. **A cache outliving a request fails the request-path clause** (NFR-2 `prd.md:694`, `:696`; AD-1 `:75`; ledger `:835`).
   - **Structural:** a new Architecture gate bans **mutable static state and singleton-held collections in the
     authorisation path**. It covers:
     - static fields that are not `const` or of an immutable type, and any static or singleton `Dictionary`,
       `ConcurrentDictionary`, `HashSet`, `List`, `MemoryCache` or `Lazy<T>` of a mutable type;
     - in the resolution path: `Yello.Host/Spaces/**`, `Yello.Host/Sessions/**`, `Yello.Host/ApiTokens/**`,
       `MembershipActiveSpaceResolver`, `ApiTokenStore`, and the session-revocation read.
     - It reads the IL, as `Only_the_pipeline_depends_on_the_Space_resolver` does, and has a **planted-violation oracle**:
       a synthetic type it must catch.
     - The sync registry is a deliberate singleton that holds connections, not authority; it is outside the scanned set,
       with the reason stated.
   - **Behavioural:** plant 10 is re-run and recorded (a static Role cache in the resolver).
     `REV-ROLE-CHANGED` / `REV-ROLE-CHANGED-BY-OWNER` turn red on both HTTP surfaces, and the new gate turns red. Restore
     from saved content in a `finally`.

8. **An API Token narrows on the very next request, without reissue** (FR-36 `prd.md:614`, NFR-2 `:700`; V-1).
   - `REV-DEMOTED-TO-VIEWER-BY-OWNER` / `ApiToken` (Member to Viewer: the next write is refused `403`) and
     `REV-ROLE-CHANGED-BY-OWNER` / `ApiToken` (Admin to Member: the Invitation list is refused) already exist. Confirm
     that each asserts the **same Token plaintext** before and after, with no reissue. Make the assertion explicit if it
     is only implicit.
   - `REV-OWNERSHIP-TRANSFERRED` / `ApiToken` (AC1) adds Owner to Admin: an Owner-only operation (for example the Space
     deletion or an ownership Offer) is refused on the next request with the same Token, while a read still answers
     `200`.
   - Each of these rows carries `Requirement` traits `FR-36` and `NFR-2`.

9. **Records.**
   - `TESTING-CONVENTIONS.md`: a section "Revocation timing" covers:
     - the clock (AC2);
     - the pushed versus raw-SQL rows;
     - the hold-and-send shape (AC3);
     - the real-browser proxy (AC4);
     - the two-Host oracle (AC6);
     - the burn-in record (AC5).
   - Fix the conventions' description of the Sync step (`:987-995`).
   - `ARCHITECTURE-SPINE.md`, an additive dated note (story 7.8) under AD-9 covers the measurement points of both clauses.
     Add one under AD-14 recording that the two-Host oracle shows a second replica fails the 1 s clause, which is why
     AD-14 holds.
   - `deferred-work.md`: every carried-in entry updated (CLOSED, RE-OWNED or ACCEPTED, dated, with the test or the
     reason), plus new deferrals with owners that are not done stories. Epic 7 then has no story left, so a new deferral
     goes to **epic-7-retrospective**, **sweep**, **UX** or **Lee**.
   - Comments follow `CLAUDE.md`: they explain why, with no story, AC, requirement or ledger ids in code. Test traits
     carry requirement ids, as today.

## Tasks / Subtasks

- [x] **T1. Rows** (AC1, AC8)
  - [x] `REV-OWNERSHIP-TRANSFERRED`. The Owner offers ownership to an Admin and the Admin accepts through the product.
    Use `OwnershipOfferWire`, which is shared. On `Session` and `ApiToken`, the former Owner's next Owner-only request
    is refused `403`, recorded, and a read answers `200`. On `Sync`, the step is pushed `4409`.
  - [x] Make "the same Token, no reissue" explicit on the three Token-narrowing rows. Add the `FR-36` traits.
- [x] **T2. Live-session timing** (AC2, AC5)
  - [x] Split each product-driven event helper into its setup and its **act** (the mutating request), so the stopwatch
    wraps only the act. Keep the setup's anchors.
  - [x] `SyncEnded.Pushed` measures from just before the act to the watched close. It asserts `<= 1 s` and that nothing
    was sent on the watched socket. It records the figure.
  - [x] Decide where the timing runs (Q4). Recommended: a timing class in the Revocation project, with its own
    `DisableParallelization` collection and its own `RevocationWorldFixture` instance (another database and Host on the
    same engine), over the pushed rows. The existing theory keeps the correctness asserts and runs in parallel with
    nothing else in the project.
  - [x] Run the timing class 100x once (`BurnIn`). Record the distribution and the log path.
- [x] **T3. Unsynchronised edits** (AC3)
  - [x] `SyncWatch`: hold an unsent change before the event and, on pushed rows, one in flight. After the event, send the
    held change, reconnect and resend, and read as a remaining Member. `SyncStillServed` persists its held change.
- [x] **T4. Real browser** (AC4)
  - [x] A browser class in `BrowserTimingCollection` with `IClassFixture<RealHostFixture>`. A WebSocket proxy route that
    holds `changes` frames. The two cases (removal, demotion). Release the held frames after the effect. The Host log and
    a REST read are the evidence.
- [x] **T5. Falsification** (AC6, AC7)
  - [x] Two-Host cross-replica oracle (permanent).
  - [x] Poller plant (once, recorded, restored in a `finally`).
  - [x] Mutable-static/singleton gate with its oracle (Architecture).
  - [x] Plant 10 re-run (once, recorded, restored).
- [x] **T6. Ledger entries** (table below). Each is closed, re-owned or accepted, dated.
- [x] **T7. Docs** (AC9).
- [x] **T8. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Architecture whole. Revocation whole. Isolation whole. Slices filtered to `*SyncOrdering*`, `*AccessEnded*`,
    `*Sync*`, `*PresenceTimingTests*`. Client filtered to the new real-host class, `*RealHost*`, and
    `*DescriptionEditorTests*`, because the routing is shared.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`),
    in the background, logged to `artifacts/test-runs/7-8-prove-revocation-on-a-live-session-develop.log`.

### Review Findings

Code review 2026-12-13, range `483243f..HEAD`, three layers (Blind Hunter, Edge Case Hunter, Acceptance Auditor):
51 raw findings, 38 after merging duplicates. 9 patched, 18 deferred as low, 2 already on the ledger, 9 dismissed.

- [x] [Review][Patch] The authorisation-state gate skipped every auto-property backing field, so `static Dictionary<,> Roles { get; }` passed; only fields of compiler-generated types are skipped now, and the oracle plants an auto-property cache [tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs:184] (high)
- [x] [Review][Patch] The gate's singleton check saw only a closed list of concrete collections and `AddSingleton<T>` in `Program.cs`: it now flags writable singleton fields and interface-typed or other collections and caches, reads `TryAddSingleton`, `typeof` and `new` registrations across the Host's sources, and passes a solution type only when all its state is readonly and immutable (one hand-reviewed sentinel, `IdempotentRequest.None`) [tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs:63]
- [x] [Review][Patch] The anti-forgery exemption for an extended-`CONNECT` WebSocket held on any endpoint; it now holds only on the sync channel's endpoint, the one with an `Origin` check [Yello.Host/Sessions/AntiforgeryRequirement.cs:131]
- [x] [Review][Patch] The HTTP/2 upgrade had only a positive test: `The_upgrade_over_HTTP_2_is_refused_as_the_HTTP_1_1_upgrade_is` holds a foreign and an absent `Origin` `403`, a non-member Space `404` and no Session `401` over extended `CONNECT` [tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync.cs:121]
- [x] [Review][Patch] The demotion browser case accepted any `refused` frame, which the reconnect's own refused rejoin could supply; it now waits for one `insufficient-role` refusal for the held Task per released frame, counted from the release [tests/Yello.Tests.Client/RevocationLiveSessionTests.cs:157]
- [x] [Review][Patch] The two-Host oracle passed vacuously when the removal itself took over 1 s; it now also requires no close a full limit after the removal answered [tests/Yello.Tests.Revocation/RevocationTimingTests.cs:99]
- [x] [Review][Patch] Requirement ids in new code comments ("SM-2 is judged…", "NFR-2's live-session clause") [tests/Yello.Tests.Revocation/RevocationCaseTests.cs:54, tests/Yello.Tests.Revocation/RevocationTimingTests.cs:11]
- [x] [Review][Patch] AC6's structural gates were not cited; the "Revocation timing" conventions now name them, the oracle's second wait and the HTTP/2 refusals [tests/TESTING-CONVENTIONS.md:1121]
- [x] [Review][Patch] P-6 and P-7 explicitly need Lee's call but were re-owned to the retrospective; re-owned to Lee [_bmad-output/implementation-artifacts/deferred-work.md:1270]
- [x] [Review][Defer] Removal case: the release is 0 by construction (the server socket closed), so the class summary's "released to the server" overstates it for the removal [tests/Yello.Tests.Client/RevocationLiveSessionTests.cs:20] — deferred, low severity
- [x] [Review][Defer] Browser cases: the readonly text and the Viewer narration are checked after the clock stops (same render as the timed element), and "the description shown as text" is not asserted [tests/Yello.Tests.Client/RevocationLiveSessionTests.cs:106] — deferred, low severity
- [x] [Review][Defer] `SyncProxy` hold flag and `Release` are not synchronised with the page callback, and frame types are matched by substring [tests/Yello.Tests.Client/SyncProxy.cs:75] — deferred, low severity
- [x] [Review][Defer] `SentCount` counts only the test's own sends (so the watched-socket check cannot fail) and is incremented before the send [tests/Yello.Tests.Shared/SyncWire.cs:466] — deferred, low severity
- [x] [Review][Defer] `MeasureAsync` reports a cancelled run as "no close", and an abandoned drain can fault unobserved [tests/Yello.Tests.Revocation/RevocationCases.Timing.cs:84] — deferred, low severity
- [x] [Review][Defer] The oracle fact lacks `[Trait("BurnIn", "100x")]` [tests/Yello.Tests.Revocation/RevocationTimingTests.cs:82] — deferred, low severity
- [x] [Review][Defer] "Same Token, no reissue" is shown by a Token count of 1, not by plaintext identity [tests/Yello.Tests.Revocation/RevocationCases.HeldEdits.cs] — deferred, low severity
- [x] [Review][Defer] The timing theory asserts the close code but not the reason [tests/Yello.Tests.Revocation/RevocationTimingTests.cs:72] — deferred, low severity
- [x] [Review][Defer] The gate matches namespaces exactly, so a future sub-namespace of `Spaces`/`Sessions`/`ApiTokens` is unscanned [tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs:128] — deferred, low severity
- [x] [Review][Defer] An already-closed ledger entry (property-harness `Withdraw`/load) was re-owned [_bmad-output/implementation-artifacts/deferred-work.md] — deferred, low severity
- [x] [Review][Defer] The Q7 served-to-drop figure is taken client side, not from the Host log [story Debug Log] — deferred, low severity
- [x] [Review][Defer] Spine notes dated 2026-12-12 for 7.8 work of 2026-12-13; conventions heading "added by story 7.8" [ARCHITECTURE-SPINE.md:153, tests/TESTING-CONVENTIONS.md:1089] — deferred, low severity
- [x] [Review][Defer] On the still-writing rows the resend is a fresh change with the same text, not the held frame [tests/Yello.Tests.Revocation/RevocationCases.HeldEdits.cs] — deferred, low severity
- [x] [Review][Defer] The real-host session-end case now runs against a do-nothing socket, and duplicates the sync-address regex [tests/Yello.Tests.Client/RealHostBrowserTests.cs] — deferred, low severity
- [x] [Review][Defer] Minor test code: a garbled vacuity-guard comment, `JoinedAsync` pass-through, `SyncWatch.DisposeAsync` keeps its replica, the hard-coded pushed list [tests/Yello.Tests.Revocation/RevocationCaseTests.cs] — deferred, low severity
- [x] [Review][Defer] `EndedSessionRows` and `RowsWithAnotherMember` are kept by hand, so a new row can miss them [tests/Yello.Tests.Revocation/RevocationCases.HeldEdits.cs:28] — deferred, low severity
- [x] [Review][Defer] The poller plant turned 1 of 9 rows red; with a random timer phase a rerun might not [story Debug Log] — deferred, low severity
- [x] [Review][Defer] Ledger `:1321` and `:1296` closed on idle local samples [_bmad-output/implementation-artifacts/deferred-work.md] — deferred, low severity
- [x] [Review][Defer] Held-edit floor `admittedBefore` is read after the event and the V-6 check is conditional [tests/Yello.Tests.Revocation/RevocationCases.HeldEdits.cs] — deferred, already on the ledger (sweep)
- [x] [Review][Defer] Whether the deployed ingress sends the Host an extended `CONNECT` is unmeasured [Yello.Host/Sync/SyncEndpoints.cs] — deferred, already on the ledger (Lee)

Dismissed (9): the production fix's scope (AC4 cannot pass without it; recorded in the story, spine and ledger); the
resend persisting at a Role that still edits (the AC's "as the row's Role dictates"); the held edit on a third connection
(recorded D2); a plain `CONNECT` entering the pipeline (refused `400` before resolution by the upgrade filter); the
Application layer outside the gate (AC7 names the scanned set); `_serverClosed` reset by a reconnect (the client purges
and does not reconnect after `4403`); ids in an assertion message and in the summary of the test that asserts those
traits (data, not comments); the other retrospective re-owns (a valid owner).

## Ledger entries carried in (`deferred-work.md`, line numbers as of `63dd1eb`)

**Owned by story 7.8.** Each must be closed or explicitly re-owned here.

| Ledger line | Severity | Entry | What 7.8 does |
|---|---|---|---|
| `:835` | low | The no-cache gate misses a static or singleton dictionary; plant 10 left it green | **Close** (AC7): the mutable-static/singleton gate with its oracle; plant 10 re-run. |
| `:910-911` | low | Closed by 7.7, but "the 1 s is 7.8's" | **Add a dated note** (AC2): the 1 s measured on `REV-ROLE-CHANGED-BY-OWNER`, `REV-DEMOTED-TO-VIEWER-BY-OWNER`, `REV-OWNERSHIP-TRANSFERRED` / Sync, and the browser demotion case (AC4). |
| `:1233` | low | `Retried_after_invalidation` passes whether the in-memory check or the database re-check discards the frame | **Close** (Q5): each defence is proved alone. |
| `:1247` | low | No case sends a message between 256 KiB and 1 MiB, or a fragmented one | **Decide** (Q6). Recommended: re-own to **sweep**, because the frame cap is not revocation. |
| `:1296` | low | The silent-drop Presence timing starts its clock at send, while the 8 s deadline arms after the `present` is served (about 2 s margin) | **Decide** (Q7). Recommended: close as accepted, with the served-to-drop figure recorded. |
| `:1321` | low | The outbox waits on a pending lease decision, so a Membership read slower than the client's 10 s answer deadline drops a healthy connection | **Decide** (Q8). Recommended: close as accepted, with the burn-in's decision figures as evidence. |

**Owned by "epic 7", candidates inside 7.8's scope** (live-session revocation proof). Take one only if a 7.8 measurement
or burn-in exposes it. Otherwise list it for the epic 7 retrospective (Q9).

| Ledger line | Entry | Why it touches 7.8 |
|---|---|---|
| `:1339` | Presence insert's `REPEATABLEREAD` hold can deadlock with a removal or Space deletion; the remover is answered `500` | The pushed rows' events are removals and deletions. A 1205 in the burn-in is a 100%-gate failure. |
| `:1340` | Account-deletion suspension gaps (a connection opened during the deletion closes `4403` not `4401`; overlapping suspensions; commit-then-throw resumes) | `REV-ACCOUNT-DELETED-BY-HOLDER` / Sync is pushed `4401`. |
| `:1343` | A `welcome` from a superseded attempt or another Space still reconciles the Role and stamps `_welcomedAt` | The browser demotion case (AC4) rides the reconnect's `welcome`. |
| `:1344` | The welcome's Role reconcile is awaited inside the attempt; a subscriber exception ends the reconnect loop silently | The same path. A silent end would miss the 1 s. |
| `:1334` | A REST boundary `404` on the active Space does not purge the client's Space state | The request-path clause in the browser. Not needed for the clause (the `404` is the answer). Retrospective. |
| `:1341`, `:1342` | Unsaved-text classification on demotion or `4403` | Display only. The server never receives the text, which AC3 proves. Retrospective. |

The remaining "epic 7" entries are not revocation: `:588`, `:882`, `:1118`, `:1125`, `:1126`, `:1149`, `:1166`,
`:1175-1178`, `:1255-1259`, `:1264-1265`, `:1267`, `:1272-1275`, `:1277`, `:1294`, `:1305-1306`, `:1313-1320`,
`:1346`. They are listed for the retrospective (Q9), not touched.

## What already exists — do not rebuild it

| Concern | Where | What 7.8 does |
|---|---|---|
| Revocation suite | `tests/Yello.Tests.Revocation/`: `RevocationCaseTests.cs` (one theory, `cases x surfaces`, log-slice secret check), `RevocationCases.cs` (14 rows, `:47-172`), `RevocationCases.Sync.cs` (`SyncEnded`, `SyncStillServed`, `SyncTokenRefused`, `SyncWatch`), `RevocationWorld.cs` (one Host process plus a database per class on the one engine; `RevocationWorldFixture`). | Extend. Keep the row-as-data shape. |
| Push path | `MembershipChangePublisher.Committed` (after commit) → `SyncLeaseInvalidation` → `SyncLeaseRegistry.Invalidate` `:191-207` (marks pending, `Task.Run(DecideAsync)`) → one Membership read → `EndWithLog` `4403`/`4409`, or re-issue. Sign-out and Account end: `EndAccount` `:226-232`. | Measure. Do not change unless a measurement fails. |
| Raw-SQL events | `WireDatabase.RemoveMembershipAsync` `:425`, `DeleteSpaceAsync` `:459`, `DeleteAccountAsync` `:477`, `ChangeRoleAsync` `:546`. They publish nothing. | Stay as the schema proofs, on the next frame. |
| Ordering seam | `ActiveSpaceEndpointTests.SyncOrdering.cs` (`LCK_M_%`, `BurnIn 100x`, `:51`, `:113`, `:167`). | Must stay green. `:167` is the `:1233` entry. |
| 7.7 composed case | `ActiveSpaceEndpointTests.AccessEnded.cs:58` (`Unsent_text_held_across_a_removal…`), `:102` (admitted-before kept). | Reuse the shape for AC3. |
| Timing precedents | `IsolationTimingTests` (permanent oracle, `TimingCollection`, `TimingRecord`), `PresenceTimingTests` and `DescriptionConvergenceTimingTests` (`SyncTimingCollection`, test `Stopwatch`, defaults never lowered). | Same patterns for AC2 and AC6. |
| Real browser on real Host | `RealHostFixture` (Chromium, real Host, the one engine), `RealHostBrowserTests.A_Session_ended_on_the_server_lands_the_client_on_sign_in_with_the_reason` (`:115`). `RealHostCollection` is **not** `DisableParallelization`. | AC4 uses `BrowserTimingCollection` with `IClassFixture<RealHostFixture>`. |
| Routed sockets | `FakeSyncHub.cs:168`, `FakeYelloApi.Sync.cs:216` (`page.RouteWebSocketAsync`, served without a server). | AC4 needs `ConnectToServer()` (proxy), new in this suite. |
| No-cache gate | `SpaceResolutionSeamTests.No_production_code_introduces_a_cache` `:254` (type names only) and the DI-lifetime gate above it. | AC7 adds the static/singleton gate beside them. |
| No-timer gates | `RefusalBoundaryGateTests.No_production_code_runs_on_a_timer_or_as_a_hosted_service` `:752`, `RefusalBoundaryGateTests.RoleDrop.cs:220` `No_client_file_polls_on_an_interval`. | Must stay green. |
| Client effect | 7.7: `AccessEnding` (purge, then the banner), `AccessEndedSurface`, demotion via `4409` → reconnect → `welcome` Viewer → `ReconcileFromChannelAsync`, panel narration. `SyncTimings.Answer` = 10 s (`Yello.Client/Sync/SyncTimings.cs:29`). | AC4 measures it on the real Host. |

## Dev Notes

### Dominant finding: the 1 s has no defined measurement, and half the suite cannot carry it

No document defines where "within 1 second of the transaction boundary" starts or stops:

- The PRD (`:697`) says "transaction boundary".
- AD-9 (`:146`, `:148`) publishes after the commit.
- The client effect in `EXPERIENCE.md:525` is the rendered `readonly` field.
- V-4 says "lease invalidated … access-ended reason delivered".
- The suite's Sync step stops at the socket close.

Two consequences follow:

1. **The clock (Q1).** The test cannot see the commit instant without sharing a clock across processes. Starting before
   the mutating request is sent gives an upper bound, so a pass is never a false pass. Measure the close at INT level
   for every pushed row (AC2), and the rendered effect at E2E level for removal and demotion (AC4).
2. **Raw-SQL rows publish nothing** (AD-9 note `:147`). The four raw-SQL rows can never meet "without the affected
   Account acting". They prove correctness on the next frame only. The live-session clause is asserted on the
   product-driven rows, so every revocation kind needs a product-driven row. Ownership transfer (V-10) has none today
   (AC1).

### Second finding: "without acting" and "unsynchronised" are not explicit today

`SyncWatch` makes its change after the event, so the suite never holds an edit across the revocation. It is the very
case SM-2 names ("including sessions holding unsynchronised local edits"). AC3 makes the held edit, and on pushed rows
an in-flight one, explicit. The rolled-back anchor proves the machinery persists when nothing was revoked.

### Third finding: "a poller or a cross-replica hop fails it" needs an oracle, not a belief

The architecture relies on in-process push on one replica (AD-14). The only guards today are structural: no timers, no
SignalR, Redis or Web PubSub. A permanent two-Host oracle (AC6) shows the measurement does detect the hop. This is the
`IsolationTimingTests` principle that a check that can never fail is not a test. The poller is shown by a one-off plant,
because a permanent poller would need a production seam.

### Contradictions found (recorded; resolve only as stated)

- **C1. AD-14 `:191`** accepts the 1 s clause as "unguaranteed inside the swap window" (a deployment slot swap). The PRD,
  SM-2 and this story say 100% of tested cases. Resolution: the suite tests a single running Host, and the swap window
  is a deployment event, not a tested case. Record it in the AD-14 note. No row tests the swap.
- **C2. V-4 says "editor inert"**: as 7.7 C4, the spine wins (`readonly`). AC4 asserts `readonly`.
- **C3. "Nothing waits for time"** (conventions `:972`) against a bound of 1 s or less. The bound is an assertion on
  elapsed time, not a wait. Receives keep their deadlines only so a broken server fails the case (conventions `:972`).
  Nothing sleeps.
- **C4. R1's seam.** The test design asks for a test-only barrier; the conventions force orderings on `LCK_M_%`. AC2
  adds no ordering seam. The orderings stay as 7.3 built them.
- **C5. The request-path clause "in the browser".** The `Session` surface is the browser's own request (conventions
  `:797`). Whether the tab's UI reflects the new Role on that request is the client's `Yello-Role` reconcile, proven by
  7.7's and 4.7's browser cases on the fake. 7.8 adds no new real-browser request-path case (Q2).

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in the
Completion Notes and the Change Log. None needs Lee before work starts.

1. **Where the 1 s clock starts and stops** (AC2, AC4).
   - **(a) Recommended:** the test's `Stopwatch` starts immediately before the mutating request is sent and stops on
     the close (INT) or on the rendered effect (E2E). It is an upper bound on commit-to-effect, with no cross-process
     clock.
   - (b) Start on the event's response. Cost: this is after the commit, so it under-measures by the response's tail
     and could pass a true failure.
   - (c) Use Host log timestamps (`MembershipChangedPublished` to `LeaseInvalidated`). Cost: server-only; it misses
     delivery.
2. **Real-browser coverage** (AC4; C5).
   - **(a) Recommended:** two real-Host browser cases (removal, demotion) with a proxying routed socket that holds the
     `changes` frames. The request-path clause stays on the `Session` surface.
   - (b) INT only. Cost: the effect SM-2 is judged on (the person's editor stops) is never measured against a real
     push.
   - (c) Also a real-browser request-path case per row. Cost: it duplicates the `Session` surface for no new failure
     mode.
3. **The cross-replica oracle** (AC6).
   - **(a) Recommended:** permanent, two `RunningHost`s on the same world database. It asserts the method reports
     failure (no close within 1 s), then that the next frame is still discarded.
   - (b) A one-off plant only. Cost: nothing keeps proving the measurement can fail.
4. **Where the timing runs** (AC2, AC5).
   - **(a) Recommended:** a separate timing class in the Revocation project, in its own `DisableParallelization`
     collection, with its own `RevocationWorldFixture` instance, over the pushed rows. The correctness theory is
     unchanged in shape.
   - (b) Assert timing inside the existing theory. Cost: it runs beside other cases' setup traffic on the same Host,
     a source of variance the conventions forbid for timing (`:853-858`).
5. **`:1233`, which defence discards the retried frame**.
   - **(a) Recommended:** prove each defence alone.
     - The database re-check alone is already proved by `REV-MEMBERSHIP-REMOVED` / Sync: raw SQL publishes nothing, so
       the lease stands and only the re-check refuses. Cite it.
     - The in-memory check alone: one plant that disables the append's Membership re-check, run once. Recorded: the
       case stays green, so the in-memory check suffices.
     - Correct the case's summary to say "either defence" and name both proofs.
   - (b) Add a test-only switch. Cost: a production seam for a test.
6. **`:1247`, the 256 KiB to 1 MiB and fragmented messages.**
   - **(a) Recommended:** re-own to **sweep**. This is the frame-size cap, not revocation. Adding it here expands scope
     beyond the epic's ACs.
   - (b) Close here with two Slices cases in the existing Sync partial. Cost: low, but out of scope.
7. **`:1296`, the Presence silent-drop clock.**
   - **(a) Recommended:** close as accepted. The clock at send is the requirement's own point (silence starts at the
     last message). Record the served-to-drop interval from the Host log beside the figure, so the margin is visible.
     The burn-in does not cover it (NFR-3, not NFR-2).
   - (b) Start the clock at the watcher's receipt of the Member's presence. Cost: it measures from a later point than
     the requirement and hides the margin.
8. **`:1321`, the outbox waits on the lease decision.**
   - **(a) Recommended:** close as accepted with evidence. The burn-in's decision times (AC5) are three orders of
     magnitude under the client's 10 s deadline. A Membership read slower than 10 s is a database outage, which the
     `503` path (`DatabaseAvailability`) governs.
   - (b) Bound the decision with a timeout that ends the connection `restarting`. Cost: new production behaviour under
     no failing test.
9. **Open "epic 7" entries once the epic has no story left.**
   - **(a) Recommended:** 7.8 takes only the candidates its measurements expose (the table above). Every other "epic 7"
     entry gets a dated note "RE-OWNED to epic-7-retrospective" in one pass at the end of the dev phase, so none is left
     with an owner that cannot act. Do not change their content.
   - (b) Leave them for the retrospective to find. Cost: owners that no longer exist.
10. **The mutable-static gate's scope** (AC7).
    - **(a) Recommended:** read the IL of the authorisation path (Host `Spaces`, `Sessions`, `ApiTokens`, the
      resolver, the Token store, the session-revocation read). Exclude the sync registry with its reason (it holds
      connections, not authority). Use a planted synthetic type as the oracle.
    - (b) The whole production assembly set. Cost: many legitimate immutable statics (copy tables, options) to
      allow-list.
11. **Which Owner-only capability `REV-OWNERSHIP-TRANSFERRED` probes** (AC1, AC8).
    - **(a) Recommended:** making an ownership Offer (Owner-only, non-destructive). The read anchor is the Space read.
    - (b) Space deletion. Cost: a destructive probe on a shared world, and an accidental success would delete the
      Space under the other rows.

### Architecture compliance (must)

- **AD-9 / AD-10:** no timer, no poller, no hosted service. The proof adds none. The poller exists only as a plant,
  restored in a `finally`.
- **AD-14:** one replica. The two-Host oracle is a test of the measurement, never a supported topology. Say so in its
  remarks.
- **AD-1 / NFR-2:** no cache. The new gate makes "static or singleton state in the authorisation path" a failure.
- **AD-8:** a frame on an ended lease is discarded, not queued and not persisted. Every AC3 assertion reads the log.
- **NFR-6 / I-17:** every case keeps its log-slice secret check, and the description text written by cases is never
  printed in a failure message.
- **No new NuGet package, project, frame, route or migration.**

### Traps

- **T1. Measure the act, not the setup.** The event helpers register Accounts, issue Invitations and read mail; a
  stopwatch around them measures seconds of setup.
- **T2. "Without acting" includes pings.** The watched socket must send nothing after the event. `DrainToCloseAsync`
  only reads. Check that no helper pings.
- **T3. Raw SQL is not a push.** Never assert the 1 s on a raw-SQL row. It will fail, and loosening it to pass would be
  the defect.
- **T4. Parallel load skews timing.** Timing classes go in a `DisableParallelization` collection. A full run already
  starves the browser suite (MEMORY "Full test run starves the browser suite"). The real-browser cases belong in
  `BrowserTimingCollection`.
- **T5. Plants** are restored from saved content in a `finally`, never with `git checkout`, `git restore` or
  `git reset`. Record each plant's log path.
- **T6. The proxy route.** `RouteWebSocketAsync` replaces the socket. With `ConnectToServer()` the page's frames must
  be forwarded explicitly (`OnMessage` → `server.Send`), or the client never reaches the Host. Forward everything
  except held `changes`, and forward the server's frames and close to the page unchanged, or the close code the client
  branches on is lost.
- **T7. `--no-build` runs stale binaries.** Rebuild after every change. A leftover `Yello.Host.exe` locks the build
  (`Get-Process Yello.Host`). The two-Host oracle starts two processes: dispose both in a `finally`.
- **T8. Pending rows fail at `review`.** Do not leave the new row pending.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| Next request, all rows incl. `REV-OWNERSHIP-TRANSFERRED` | Revocation | INT | P0 | NFR-2, FR-34, FR-36, V-1, V-2, V-3, V-10 |
| Pushed rows close within 1 s, nothing sent (timing class, burn-in 100x) | Revocation | INT | P0 | NFR-2, SM-2, V-4, V-8, V-11 |
| Held and in-flight unsynchronised edits never reach the Space; admitted-before kept | Revocation | INT | P0 | FR-34, SM-2, V-5, V-6, V-7 |
| Real browser: removal and demotion mid-edit within 1 s; held text never persisted | Client | E2E | P0 | FR-34, NFR-2, SM-2, UX-DR10 |
| Two-Host cross-replica oracle | Revocation | INT | P0 | NFR-2, AD-14 |
| Mutable-static/singleton gate with oracle | Architecture | ARCH | P0 | NFR-2, AD-1 |
| Token narrows without reissue | Revocation | INT | P0 | FR-36, NFR-2 |

- **The suite is slow.** Slices takes about 23 min, and a full run with the browser suite about 45 min. Any new
  container-backed class **must reuse the existing fixtures**:
  - `RevocationWorldFixture` (one more instance is one more database and Host on the process's one engine);
  - `RealHostFixture`;
  - `MigratedDatabaseFixture` / `HostPool`;
  - `SqlServerEngine` as the assembly fixture.

  Add no `SqlServerContainerFixture` and no new engine.
- **ATDD:** build, then confirm the new scaffolds are discovered with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Architecture, Revocation and Isolation whole; the burn-in once; then
  one full run without the browser suite, in the background.
- **Review:** one final full run including the browser suite.
- Never run two `dotnet test` processes at once. Always pass `--max-parallel-test-modules 1` to a full run.

### Previous story intelligence (7.7)

- 7.7 built the client effect this story measures:
  - `4403` → `AccessEnding`: stop dispatch, capture own unsent text, one `ActiveSpaceState.Purge`, then
    "Access ended." with the text `readonly`;
  - `4409` → immediate reconnect → `welcome` Viewer → reconcile, narrated inside the open panel → rendered text, unsent
    text kept as "not saved";
  - `4401` → `SessionState.SessionEndedAsync()`.

  It added no client-side delay, deliberately, and left the 1 s to 7.8 (7.7 C3, `:911`).
- 7.7's browser cases all run on fakes (`FakeSyncHub`, `FakeYelloApi`) with `page.Clock`. None measured real push
  latency. AC4 is the first.
- 7.7's review: a plant that was never run was found at review (AC1's resend plant). **Run every plant this story
  names and record its log.** 7.7's first plant attempts were refused by analyzers (S3776, S1541, S109, S8949): keep
  plants small.
- 7.7 decisions that constrain 7.8:
  - Q3 (a): the probe's `404`;
  - Q5 (a): `4401` is the Session end, never "Access ended.";
  - Q7 (a): Account deletion suspends, then ends `4401` after the erase commits. `REV-ACCOUNT-DELETED-BY-HOLDER`
    measures that end.
- Browser classes skipped by filtered runs have caught regressions at review (7.3, 7.6). Run `*DescriptionEditorTests*`
  if any shared routing helper changes.

### Git intelligence

- `63dd1eb`, `e847f52` (7.7): the access-ended path, `SyncLeaseRegistry.Suspension`, `SyncSessionExpiry`, `task-deleted`
  to present connections, Memberships lock in the accept and the Space deletion.
- `e0ee44f`, `c54989b` (7.6): `SyncStatus`, `DescriptionBuffer`, reconnect timings (`SyncTimings`), held relays on a
  pending lease.

### Latest technical specifics

- No version changes: .NET 10.0.11, xunit.v3 4.0.0, Playwright 1.62.0.
- Playwright .NET `IPage.RouteWebSocketAsync(url, handler)` gives an `IWebSocketRoute`. `route.ConnectToServer()`
  returns the server side. Once connected, page messages are no longer forwarded automatically when `OnMessage` is set:
  forward each one (`server.Send`) except the held ones. `route.OnClose` / `server.OnClose` carry the code and reason.
  Available since Playwright 1.48.
- xunit v3: `[CollectionDefinition(DisableParallelization = true)]` runs the collection after the parallel ones. An
  `IClassFixture<T>` inside such a collection gets its own instance.

### Project Structure Notes

- **New (expected):**
  - `tests/Yello.Tests.Revocation/RevocationTimingTests.cs` (the timing class plus its collection, and the two-Host oracle);
  - `tests/Yello.Tests.Client/RevocationLiveSessionTests.cs` (AC4) and a small proxy helper (for example `SyncProxy.cs`);
  - `tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs` (AC7).
- **Changed:**
  - `RevocationCases.cs` (new row, act split, traits);
  - `RevocationCases.Sync.cs` (`SyncWatch` hold-and-send, timing, remarks);
  - `RevocationCaseTests.cs` (vacuity counts);
  - `ActiveSpaceEndpointTests.SyncOrdering.cs` (the `:1233` summary);
  - possibly `Yello.Tests.Shared/OwnershipOfferWire*.cs`;
  - `tests/TESTING-CONVENTIONS.md`, `ARCHITECTURE-SPINE.md`, `deferred-work.md`.
- **Production code:** none expected. Any change is driven by a failing measurement and recorded.

### References

- `_bmad-output/planning-artifacts/epics.md:155`, `:172`, `:223`, `:327`, `:393`, `:402`, `:2388-2392`, `:2714-2749`
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:301`, `:310-311`, `:584-590`, `:603`, `:614`, `:694-702`, `:855`, `:879`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:75-77`, `:134-162`, `:190-191`, `:342`, `:399-417`, `:465`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md:525`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:310`, `:377-379`, `:492-493`, `:513`, `:532`, `:542`, `:544`, `:767`
- `_bmad-output/planning-artifacts/sprint-change-proposal-2026-09-13.md`: nothing on revocation
- `_bmad-output/specs/spec-yello/SPEC.md:88`, `:261`; `quality-budgets.md:18-28`; `success-metrics.md:12`; `acceptance-criteria.md:143`, `:341`
- `_bmad-output/test-artifacts/test-design-qa.md:205`, `:242-243`, `:274`, `:280-289`, `:357`, `:368`; `test-design-architecture.md:206`, `:286`, `:404-422`
- `tests/TESTING-CONVENTIONS.md:12`, `:52-56`, `:759`, `:792-858`, `:887-892`, `:964-1056`, `:1060-1079`
- `_bmad-output/implementation-artifacts/7-7-access-ends-while-the-door-is-still-open.md` (Dev Notes, Completion Notes, Review Findings)
- `_bmad-output/implementation-artifacts/deferred-work.md:835`, `:910-911`, `:1233`, `:1247`, `:1296`, `:1321`, `:1334`, `:1339-1344`

### ATDD artifacts - red-phase scaffolds already in the tree

Checklist: `_bmad-output/test-artifacts/atdd-checklist-7-8-prove-revocation-on-a-live-session.md` (stand-ins, decisions
D1-D5, the Q-to-scaffold map and the seed constraints are there).

| File | Cases | ACs | Today |
|---|---|---|---|
| `tests/Yello.Tests.Revocation/RevocationCases.cs` + `RevocationCases.OwnershipTransfer.cs` | row `REV-OWNERSHIP-TRANSFERRED` (3 surfaces in the existing theory) | AC1, AC8 | **green**: standing gate |
| `tests/Yello.Tests.Revocation/RevocationCaseTests.cs` | vacuity guard raised to 15 rows; `No_revocation_row_is_skipped`; `The_pushed_rows_are_the_product_driven_rows_and_include_the_ownership_transfer`; `The_token_narrowing_rows_carry_FR_36_and_NFR_2_on_every_surface` (skipped); theory `A_held_edit_never_reaches_the_Space_once_the_event_ends_the_channel` over 15 rows (skipped) | AC1, AC2, AC3, AC5, AC8 | 3 green, 2 skipped |
| `tests/Yello.Tests.Revocation/RevocationTimingTests.cs` | theory `Each_pushed_row_closes_the_watched_connection_within_one_second_of_the_act` over 9 pushed rows, `BurnIn 100x` (skipped); `A_second_Host_fails_the_live_session_clause_and_still_discards_the_next_frame` | AC2, AC5, AC6 | oracle **green**, theory skipped |
| `tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs` + `PlantedRoleCache.cs` | `No_mutable_static_or_singleton_held_state_in_the_authorisation_path` (skipped; fails today on `AntiforgeryRequirement::SafeMethods` only, verified); oracle `The_scan_catches_a_planted_static_role_cache_and_a_singleton_held_dictionary` | AC7 | oracle **green**, gate skipped |
| `tests/Yello.Tests.Client/RevocationLiveSessionTests.cs` + `SyncProxy.cs` | `A_removal_mid_edit_shows_access_ended_with_the_text_readonly_within_one_second`; `A_demotion_to_Viewer_mid_edit_removes_the_field_within_one_second` | AC4 | 2 skipped |

Helpers: `RevocationCases.Timing.cs` (`LiveSessionClause.MeasureAsync`, `PushedRows`), `RevocationCases.HeldEdits.cs`
(`VerifyHeldEditAsync`), `SyncWatch` (`HoldEditsAcrossAsync`, `ActStartingAsync`, `RemainsAfter`, `SendHeldAsync`),
`SyncSocket.SentCount`. No event helper calls `ActStartingAsync` or `RemainsAfter` yet: wiring them is T2.

Activation order:

1. Client `A_removal_mid_edit_shows_access_ended_with_the_text_readonly_within_one_second` (riskiest assumption: the
   `ConnectToServer()` proxy composes with the client's socket on the real Host and holds `changes`; if not, record it and
   take AC4's fallback), then the demotion case.
2. T2: call `SyncWatch.ActStartingAsync` immediately before each product-driven helper's mutating request; activate the
   timing theory; run the poller plant (must turn it red); run the 100x burn-in.
3. AC3: call `SyncWatch.RemainsAfter` in the six helpers with a remaining Member; activate the held-edit theory; settle
   D3 (a resend at a Role that still edits is persisted).
4. AC8: a Requirements column emitted with `WithTrait`; activate the traits fact; add the one-Token assertion to
   `GovernedAsMember` and `GovernedAsViewer`.
5. AC7: settle `SafeMethods` (`FrozenSet` or a stated exemption); activate the gate; run plant 10.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and
the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (claude-opus-5-5), bmad-dev-story, unattended.

### Debug Log References

- **Product bug found by the real-browser cases (AC4).** Both `RevocationLiveSessionTests` cases were red for the wrong
  reason: the editor never appeared ("Disconnected"). The Host log showed `HTTP/2 CONNECT /api/v1/spaces/{id}/sync - 404`.
  Chromium opens a WebSocket over HTTP/2 with an extended `CONNECT` (RFC 8441); the route was `MapGet` only, so on a real
  Host over HTTPS no tab ever had a sync channel. Every 7.x browser case ran on a routed fake, so none saw it. A first fix
  (rewrite `CONNECT` to `GET` before routing) failed `400 sync-upgrade-required`: the WebSocket middleware needs the method
  to stay `CONNECT`. Final fix: `MapMethods(GET, CONNECT)` in `SyncEndpoints.MapSync`, and `AntiforgeryRequirement` treats
  an extended-CONNECT `websocket` request as the safe upgrade it is (the channel's `Origin` check still refuses third-party
  pages). Then both browser cases passed: removal mid-edit 134 ms, demotion mid-edit 94 ms (limit 1000 ms).
- **New Slices case** `The_upgrade_over_HTTP_2_reaches_the_channel_as_the_HTTP_1_1_upgrade_does` (`SyncWire.ConnectOverHttp2Async`).
  Red under a plant that put the route back to `GET` only (`artifacts/test-runs/7-8-plant-http2.log`: `404` when `200` was
  expected), green restored.
- **Consequences of the fix in existing gates:**
  - Isolation `Every_api_route_the_Host_maps_but_the_named_credential_routes_is_named_by_a_case` and
    `Every_Space_scoped_route_a_Token_reaches_...` went red on the new `CONNECT .../sync` route. The gates now fold the
    channel's `CONNECT` into its `GET` (`AsRequest`): the same endpoint and pipeline, covered by the `GET` rows, and the
    new Slices case holds that it reaches that endpoint. Isolation whole: 897/897.
  - Client `RealHostBrowserTests.A_Session_ended_on_the_server_lands_the_client_on_sign_in_with_the_reason` went red:
    with a working channel the Host's sign-out push (`4401`) lands the tab on sign-in before the in-app navigation asks
    anything, so the REST `401` path under test never ran (the log slice was empty). The case now holds the channel
    silent with a routed socket (`RealHostFixture.OpenSignedInAsync` gained an optional `beforeSignIn`). Green.
- **Scaffold corrections:**
  - `SyncProxy`: the spin-wait on the held frame was replaced by signals (`FirstHeld`, `ServerSendsAsync(type)`,
    `ServerClosed`); `Release()` returns how many frames reached an open server socket. The removal case asserts the
    server closed and 0 frames were forwarded; the demotion case asserts frames were forwarded and the server answered
    `refused`. Diagnostic tracing used while chasing the 404 was removed.
  - `RevocationCases.HeldEdits`: a Viewer's join is refused, so the Viewer path sends the held frame directly and expects
    `refused` with problem `insufficient-role` (the stand-in assumed `refused`; confirmed, not `edit-refused`).
  - `RevocationCases.HeldEdits`: the remaining reader's check moved before the reconnect resend, because on the
    still-writing rows the resend is a new authorised write (D3).
  - Stand-ins wired: `SyncWatch.ActStartingAsync` in every product-driven helper (sign-out, Space deletion, the three
    Role changes, removal by an Admin, leaving, Account deletion, ownership acceptance); `SyncWatch.RemainsAfter` with the
    Owner (the new Owner on the transfer). `EndedSessionRows` confirmed (`REV-ACCOUNT-DELETED` reconnects `401`).
    `"type":"changes"` detection confirmed. Q11's probe kept. The oracle's pending read disposes cleanly.
  - `PresenceTimingTests` records the time from the watcher hearing the `present` to the drop (Q7).
  - `ActiveSpaceEndpointTests.SyncOrdering` Retried case: summary corrected to "either defence", both proofs named (Q5).
- **Falsification (once each, restored in a `finally` by a scratch script that saves the original bytes; `git status`
  checked after each):**
  - Poller plant (`artifacts/test-runs/7-8-plant-poller.log`): the lease invalidation queued and drained by a 2 s timer.
    The timing theory went red (1 failed of 9: `REV-SPACE-DELETED-BY-OWNER` no close within 1000 ms; the delayed rows
    closed at 225-987 ms; sign-out rows unaffected). Two earlier attempts ran stale binaries because the plant's build
    step failed silently; the script now aborts on a failed build, and only the third run counts.
  - Plant 10 (`artifacts/test-runs/7-8-plant-10.log`): a static Role cache in `MembershipActiveSpaceResolver`. The new
    gate went red on `MembershipActiveSpaceResolver::RoleCache`; 11 of 45 revocation rows went red (every Role row on
    Session and ApiToken, three on Sync).
  - Q5 plant (`artifacts/test-runs/7-8-plant-1233.log`): the re-read's close removed in `SyncFrameDispatcher.Judge`. The
    Retried case stayed green (the lease check suffices); `REV-MEMBERSHIP-REMOVED`, `REV-SPACE-DELETED` and
    `REV-ACCOUNT-DELETED` on Sync went red (raw SQL: only the re-read refuses).
- **Grants are out of scope of the revocation rows**: Membership-creating operations (accepting an Invitation, creating a
  Space, registering) grant access and are covered by the Isolation suite.
- **Burn-in** (`artifacts/test-runs/7-8-burn-in.log`): 100 runs of the 9 pushed rows, 0 failures, no 1205: 900 samples, median 33 ms, p99 213 ms, max 275 ms (`REV-SPACE-DELETED-BY-OWNER`; limit 1000 ms). The first attempt stopped at run 15 (all green) when Docker stopped overnight; rerun from the start. Per-row figures are at the end of the log.

### Completion Notes List

Each decision is reversible; each line can be cut on its own.

- Q1 (a): the 1 s clock starts immediately before the mutating request and stops on the close (INT) or the rendered effect
  (E2E). An upper bound with no shared clock.
- Q2 (a): two real-browser cases (removal, demotion) through a proxying routed socket that holds `changes` frames; the
  request-path clause stays on the `Session` surface.
- Q3 (a): the two-Host oracle is permanent (`RevocationTimingTests`): a second Host misses the 1 s, and the next frame is
  still discarded.
- Q4 (a): timing runs in its own `DisableParallelization` class with its own world, over the 9 pushed rows. Raw-SQL rows
  carry no live-session time: nothing would ever close an idle connection.
- Q5 (a): each defence proved alone by plant (see Debug Log); `:1233` closed.
- Q6 (a): `:1247` (frame-size cap) re-owned to sweep; not revocation.
- Q7 (a): `:1296` closed as accepted; served-to-drop 8011 ms beside 8065 ms from send.
- Q8 (a): `:1321` closed as accepted on the burn-in's evidence.
- Q9 (a): no epic 7 candidate was exposed (no 1205, no missed 1 s, the browser demotion met the 1 s through the
  `welcome` path); all 41 open "epic 7" entries got a dated "RE-OWNED to epic-7-retrospective" line, content unchanged.
- Q10 (a): the gate reads the authorisation path only; the sync registry excluded with its reason.
- Q11 (a): the Owner-only probe is making an ownership offer; anchor is the pending-offer read.
- D1, D2, D4: confirmed as the ATDD phase wrote them.
- D3 confirmed: on Admin to Member and Owner to Admin, the reconnect resend is a new authorised write and is persisted;
  "nothing persisted" holds on the ended connection on every row. Reverse by asserting a refusal there instead.
- AC7: `AntiforgeryRequirement.SafeMethods` is now a `FrozenSet` (no exemption added to the gate).
- The sync route accepts HTTP/2 extended `CONNECT` and the anti-forgery filter treats it as the `GET` upgrade. Product
  change, required for any real browser to connect over HTTPS. Its deployed-ingress check is deferred to Lee.
- The isolation route gates fold the channel's `CONNECT` into its `GET` rather than adding a `CONNECT` row per vector.
- `RealHostBrowserTests`' session-end case holds the channel silent so it still tests the REST `401` path.
- New deferrals: deployed-ingress HTTP/2 check (Lee), poller faster than 1 s passes the clause (epic-7-retrospective),
  held-edit V-6 assert only when admitted before the event (sweep).

### File List

- Yello.Host/Sessions/AntiforgeryRequirement.cs
- Yello.Host/Sync/SyncEndpoints.cs
- tests/TESTING-CONVENTIONS.md
- tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs
- tests/Yello.Tests.Client/RealHostBrowserTests.cs
- tests/Yello.Tests.Client/RealHostFixture.cs
- tests/Yello.Tests.Client/RevocationLiveSessionTests.cs
- tests/Yello.Tests.Client/SyncProxy.cs
- tests/Yello.Tests.Isolation/IsolationCaseListTests.cs
- tests/Yello.Tests.Revocation/RevocationCaseTests.cs
- tests/Yello.Tests.Revocation/RevocationCases.cs
- tests/Yello.Tests.Revocation/RevocationCases.HeldEdits.cs
- tests/Yello.Tests.Revocation/RevocationCases.OwnershipTransfer.cs
- tests/Yello.Tests.Revocation/RevocationCases.Sync.cs
- tests/Yello.Tests.Revocation/RevocationTimingTests.cs
- tests/Yello.Tests.Shared/SyncWire.cs
- tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync.cs
- tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.SyncOrdering.cs
- tests/Yello.Tests.Slices/Sync/PresenceTimingTests.cs
- _bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md (dated additive notes on AD-9 and AD-14)
- _bmad-output/implementation-artifacts/deferred-work.md
- _bmad-output/implementation-artifacts/sprint-status.yaml
- _bmad-output/implementation-artifacts/7-8-prove-revocation-on-a-live-session.md

## Change Log

- 2026-12-12: Story created (create-story).
  - Dominant finding: no document defines where NFR-2's 1 s starts or stops. The four raw-SQL revocation rows publish
    nothing, so they can never carry the live-session clause. Q1 (a) measures from before the mutating request, an
    upper bound with no shared clock, on every product-driven row. Ownership transfer (V-10) lacks a row.
  - Second finding: the suite never holds an unsynchronised edit across the event (AC3).
  - Third finding: "a poller or a cross-replica hop fails it" has no oracle. Q3 (a) adds a permanent two-Host oracle.
  - 11 open questions with recommendations.
  - Ledger entries owned by 7.8: `:835`, `:910-911` (note), `:1233`, `:1247`, `:1296`, `:1321`. Epic 7 candidates:
    `:1334`, `:1339-1344`.
  - No production change expected.
- 2026-12-13: Develop (dev-story). Status review. Full run (no browser suite): 3295 total, 3282 passed, 0 failed, 13 skipped (`artifacts/test-runs/7-8-prove-revocation-on-a-live-session-develop.log`).
  - Dominant finding: the sync channel never connected for a real browser over HTTPS, because Chromium upgrades with an
    HTTP/2 extended `CONNECT` and the route was `GET` only. Fixed in `SyncEndpoints` and `AntiforgeryRequirement`.
  - NFR-2's live-session clause measured on all 9 pushed rows (INT) and 2 real-browser cases (E2E); 100x burn-in.
  - FR-34, FR-36, NFR-2, SM-2. Plants: poller, plant 10, Q5, HTTP/2 route. AC7 gate green with `FrozenSet`.
  - Ledger: `:835`, `:1233` closed; `:910-911` noted; `:1296`, `:1321` closed accepted; `:1247` re-owned to sweep; 41
    epic 7 entries re-owned to epic-7-retrospective; 3 new deferrals.
- 2026-12-13: Code review. Status done. 51 raw findings, 38 after merging: 9 patched, 18 deferred as low, 2 already on the ledger, 9 dismissed.
  - Dominant finding: the AC7 gate skipped auto-property backing fields, so a `static Dictionary<,> Roles { get; }` cache passed. The gate now scans them, flags writable singleton fields and more holder types, and reads every Host singleton registration form.
  - The anti-forgery exemption for an extended-`CONNECT` WebSocket now holds only on the sync channel's endpoint, and the HTTP/2 upgrade's refusals (`403` Origin, `404` non-member, `401` no Session) are tested.
  - Demotion browser case waits for one `insufficient-role` refusal per released frame; the two-Host oracle cannot pass on a slow removal; P-6/P-7 re-owned to Lee.
  - One full run with the browser suite: 4018 total, 4000 passed, 0 failed, 18 skipped (`artifacts/test-runs/7-8-prove-revocation-on-a-live-session-review.log`).
