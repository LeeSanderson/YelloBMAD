---
stepsCompleted:
  [
    'step-01-preflight-and-context',
    'step-02-generation-mode',
    'step-03-test-strategy',
    'step-04-generate-tests',
    'step-04c-aggregate',
    'step-05-validate-and-complete',
  ]
lastStep: 'step-05-validate-and-complete'
lastSaved: '2026-12-12'
workflowType: 'testarch-atdd'
storyId: '7.8'
storyKey: '7-8-prove-revocation-on-a-live-session'
storyFile: '_bmad-output/implementation-artifacts/7-8-prove-revocation-on-a-live-session.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-7-8-prove-revocation-on-a-live-session.md'
detectedStack: 'fullstack'
generationMode: 'ai-generation'
executionMode: 'sequential (unattended run; one build, one dotnet test process at a time)'
generatedTestFiles:
  - 'tests/Yello.Tests.Revocation/RevocationCases.cs (row REV-OWNERSHIP-TRANSFERRED)'
  - 'tests/Yello.Tests.Revocation/RevocationCases.OwnershipTransfer.cs'
  - 'tests/Yello.Tests.Revocation/RevocationCases.Timing.cs'
  - 'tests/Yello.Tests.Revocation/RevocationCases.HeldEdits.cs'
  - 'tests/Yello.Tests.Revocation/RevocationCases.Sync.cs (SyncWatch: hold, act mark, remaining reader)'
  - 'tests/Yello.Tests.Revocation/RevocationCaseTests.cs (vacuity guard, 3 facts, 1 theory)'
  - 'tests/Yello.Tests.Revocation/RevocationTimingTests.cs'
  - 'tests/Yello.Tests.Shared/SyncWire.cs (SyncSocket.SentCount)'
  - 'tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs'
  - 'tests/Yello.Tests.Architecture/PlantedRoleCache.cs'
  - 'tests/Yello.Tests.Client/RevocationLiveSessionTests.cs'
  - 'tests/Yello.Tests.Client/SyncProxy.cs'
inputDocuments:
  - '_bmad-output/implementation-artifacts/7-8-prove-revocation-on-a-live-session.md'
  - '_bmad-output/test-artifacts/atdd-checklist-7-7-access-ends-while-the-door-is-still-open.md'
  - '_bmad-output/test-artifacts/test-design-qa.md'
  - '_bmad-output/test-artifacts/test-design-architecture.md'
  - '_bmad-output/planning-artifacts/epics.md'
  - '_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md'
  - '_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md'
  - '_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md'
  - 'tests/TESTING-CONVENTIONS.md'
  - '_bmad/tea/config.yaml'
---

# ATDD Checklist - Epic 7, Story 7.8: Prove revocation on a live session

## Story summary

As the operator deciding whether Yello can ship, I want the revocation suite to assert both NFR-2 timing clauses against
sessions holding unsynchronised edits, so the requirement the product is judged on is measured rather than believed.
Requirements: **FR-34**, **NFR-2** (both clauses), **SM-2 gate**, the live-session clauses of **FR-13** and **FR-14**,
**FR-36**, **AR-35**, AD-1/8/9/10/14, V-1..V-11, UX `EXPERIENCE.md:525`. It is a proof story: the behaviour exists (server
since 7.3, client since 7.7); 7.8 adds the measurement, the held-edit case, the falsification oracles and the missing
endpoint-driven row.

## Step 1 - Preflight

- Story `ready-for-dev`, 9 ACs, testable. No ATDD progress file existed for this story: Create mode.
- Stack: fullstack (.NET 10 Host + Blazor WebAssembly). xunit.v3, Testcontainers SQL Server (Revocation, Client), Playwright
  for .NET 1.62 (Client), Mono.Cecil (Architecture). `tea_use_playwright_utils: false`; no `project-context.md`.
- Reused, no new fixture type: `RevocationWorldFixture` (one more instance for the timing class), `RealHostFixture` (one
  more instance for the browser class, as AC4 asks), `RunningHost` (the oracle's second Host on the world's database),
  `SyncWatch`, `JoinOwnersSpaceAsync`, `OwnershipOfferWire`, `MembershipWire`, `TaskDescriptionWire`, `ProductActor`,
  `WireDatabase`, `ProductionAssemblies`, `RepositoryLayout`, `BrowserTimingCollection`.

## Step 2 - Generation mode

AI generation from the story and documents; no recording (the real-Host browser flow is the existing
`RealHostFixture.OpenSignedInAsync` path plus the Board selectors `DescriptionEditorTests` already uses).

## Step 3 - Strategy

Levels follow TESTING-CONVENTIONS and the test design: request-path and live-session INT cases in the Revocation suite
(rows as data, the existing world); the rendered effect E2E in the Client suite on the real Host; the static-state ban in
Architecture. No new project, package, engine, frame, route or migration.

| AC | Scenario | Level | Priority | Today |
|---|---|---|---|---|
| AC1, AC8 | `REV-OWNERSHIP-TRANSFERRED` on Session, ApiToken, Sync: next offer `403` recorded, read `200` at admin, one Token; Sync pushed `4409` | Revocation INT | P0 | **green** (standing gate) |
| AC1, AC5 | Vacuity guard: at least 15 rows, 3 surfaces | Revocation | P0 | **green** |
| AC5 | No revocation row is skipped (row and generated row) | Revocation | P0 | **green** |
| AC2 | The pushed rows are exactly the 9 product-driven rows; no raw-SQL row | Revocation | P0 | **green** |
| AC8 | The three Token-narrowing rows carry `FR-36` and `NFR-2` on every surface | Revocation | P0 | red |
| AC3 | Held edit (third socket) and in-flight change across every Sync row; reconnect resend; remaining reader; rolled-back anchor persists | Revocation INT | P0 | red |
| AC2, AC5 | Each pushed row closes the watched socket within 1 s of the act, nothing sent; figure recorded; `BurnIn 100x` | Revocation INT | P0 | red |
| AC6 | Two-Host oracle: no close within 1 s across the hop; the next frame on Host B closes `4403`, nothing stored | Revocation INT | P0 | **green** (permanent oracle) |
| AC7 | No mutable static or singleton-held collection in the authorisation path (IL) | Architecture | P0 | red (verified) |
| AC7 | Oracle: the scan catches a planted static Role cache and a singleton-held dictionary | Architecture | P0 | green |
| AC4 | Real browser: removal mid-edit, banner and `readonly` text within 1 s, held frames never land | Client E2E | P0 | red |
| AC4 | Real browser: demotion to Viewer mid-edit, field gone within 1 s, held frames never land | Client E2E | P0 | red |

### Not scaffolded (develop's, with reason)

- **The poller plant (AC6), plant 10 (AC7) and the `:1233` in-memory-check plant (Q5)** are one-off product-side plants,
  run once and restored from saved content in a `finally`; there is nothing to scaffold before them. Each turns a named
  scaffold red: the poller turns `Each_pushed_row_closes...` red; plant 10 turns `REV-ROLE-CHANGED` /
  `REV-ROLE-CHANGED-BY-OWNER` on both HTTP surfaces and `No_mutable_static...` red.
- **The 100x burn-in (AC5)** is a run, not a case: `RevocationTimingTests` filtered to the theory, 100 times, logged to
  `artifacts/test-runs/7-8-burn-in.log`.
- **AC1's "Membership created" rows** (accept, Space creation, registration): granting rows, covered by Isolation; a
  Debug Log note only.
- **AC9 records** (conventions, spine notes, ledger) are documents.
- **AC8 "same Token" on the two existing rows** (`GovernedAsMember`, `GovernedAsViewer`): one line each,
  `Assert.Equal(1, TokenCountAsync(view.AccountId, view.SpaceId))`, as `GovernedAsFormerOwner` does; editing active rows
  is develop's.

## Step 4 - Files

| File | Cases | ACs | Today |
|---|---|---|---|
| `tests/Yello.Tests.Revocation/RevocationCases.cs` + `RevocationCases.OwnershipTransfer.cs` | +1 row x 3 surfaces in the existing theory | AC1, AC8 | 3 green |
| `tests/Yello.Tests.Revocation/RevocationCaseTests.cs` | vacuity guard raised; +3 facts (1 skipped); +1 theory over 15 held-edit rows (skipped) | AC1, AC2, AC3, AC5, AC8 | 3 green, 2 skipped |
| `tests/Yello.Tests.Revocation/RevocationTimingTests.cs` (+ `RevocationTimingCollection`) | 1 theory over 9 pushed rows (skipped) + 1 fact (oracle) | AC2, AC5, AC6 | 1 green, 1 skipped |
| `tests/Yello.Tests.Architecture/AuthorisationStateGateTests.cs` + `PlantedRoleCache.cs` | 2 facts: 1 skipped, 1 active | AC7 | 1 green |
| `tests/Yello.Tests.Client/RevocationLiveSessionTests.cs` + `SyncProxy.cs` | 2 facts, skipped | AC4 | red |

Helpers (test code, additive): `RevocationCases.Timing.cs` (`LiveSessionLimit`, `PushedRows`, `OpenTheChannelAsync`,
`JoinedAsync`, `LiveSessionClause.MeasureAsync`), `RevocationCases.HeldEdits.cs` (`VerifyHeldEditAsync`), `SyncWatch`
(`HoldEditsAcrossAsync`, `ActStartingAsync`, `RemainsAfter`, `SendHeldAsync`, `JoinAsync`, `TaskInAsync` now internal),
`SyncSocket.SentCount`. `RevocationCaseTests.RunAsync` now opens the channel through `OpenTheChannelAsync` (same steps).

### Placeholders and stand-ins develop must wire or confirm

| Stand-in | Where | What develop does |
|---|---|---|
| `SyncWatch.ActStartingAsync(context)` - the act mark, called by **no** event helper yet | `RevocationCases.Sync.cs` | Call it in every product-driven helper immediately before the mutating request (T2): `SignOutAsync` (before the sign-out), `OwnerDeletesTheSpaceAsync`, `AdminDemotedByTheOwnerAsync`, `MemberDemotedToViewerByTheOwnerAsync`, `MemberRemovedByAnAdminAsync` (after `MembershipOfAsync`), `MemberLeavesAsync`, `HolderDeletesTheAccountAsync` (before the Account deletion, after the Personal Space's), `OwnershipAcceptedFromTheOwnerAsync` (before the acceptance). Raw-SQL rows need none. |
| `SyncWatch.RemainsAfter(context, reader)` - called by no helper yet | `RevocationCases.Sync.cs` | Call it with the Owner (or, on the transfer, the new Owner) in the six helpers named in `RowsWithAnotherMember`. |
| `EndedSessionRows` (reconnect `401`) vs the rest (`404`) | `RevocationCases.HeldEdits.cs` | Confirm `REV-ACCOUNT-DELETED` (raw SQL, closes `4403` on the next frame) upgrades `401`: the Account is gone, so its cookie is dead. |
| `StillWritingRows` (Admin to Member, Owner to Admin): the resent text is a new write at the new Role and **is** persisted | `RevocationCases.HeldEdits.cs` | See decision D3. |
| Viewer resend answered with a `refused` frame | `RevocationCases.HeldEdits.cs` | Confirm the frame type the Judge sends for `InsufficientRole` (`SyncFrameTypes.Refused` assumed; `EditRefused` exists too). |
| Owner-only probe: the offer `POST .../ownership-offers` (Q11 a); anchor: `GET .../ownership-offers/pending` on both surfaces | `RevocationCases.OwnershipTransfer.cs` | Swap if Q11 is decided otherwise. |
| `SyncProxy` detects a `changes` frame by the text `"type":"changes"` | `tests/Yello.Tests.Client/SyncProxy.cs` | Confirm the client's serialisation (no spaces). |
| Browser case seeds the Member and Admin by `WireDatabase.AddMembershipAsync` (`RealHostFixture` has no mail drop) | `RevocationLiveSessionTests.cs` | Keep, or join through an Invitation if the fixture gains a `MailDrop`. The event (removal, demotion) is always through the product. |
| `HeldText` typed with `PressSequentiallyAsync`; "held" once the proxy holds one `changes` frame | `RevocationLiveSessionTests.cs` | If the client batches the text across several frames, wait for the last keystroke's frame. |
| Banner `[role='alert']` starting "Access ended."; `textarea.description-editor[readonly]`; narration "You're now a Viewer. Read only in this Space." | `RevocationLiveSessionTests.cs` | 7.7's copy and selectors; unchanged unless 7.7's are. |
| The two-Host oracle's watched socket is left with a pending read when the clause reports failure | `RevocationTimingTests.cs` | If its disposal throws, await `verdict.Drain` after the writer's `4403` instead. |

### Seed constraints checked

- `REV-OWNERSHIP-TRANSFERRED`: the recipient joins through the product (`JoinOwnersSpaceAsync`: Invitation issued,
  accepted from `MailDrop`), so its Membership row satisfies `FK_Membership_Account` and `FK_Membership_Space`; the offer
  names the recipient's `Membership.Id` read back by `MembershipOfAsync`; the acceptance flips Owner to Admin under the
  filtered unique `UX_Membership_SpaceId_Owner` in one transaction (the product's, not the test's).
- The held edit is a change from a **third** joined connection with its own replica (`SyncWatch.JoinAsync`): a change built
  on the writer's replica after the in-flight one would depend on it and be refused for a missing cause, which would make
  the scaffold vacuous. `TaskDescriptionChange` rows are counted under the Space's session key
  (`FK_TaskDescriptionChange_Task_SpaceId_TaskId`).
- Tasks and Projects are created through the product (`SyncWatch.TaskInAsync`, the browser case's `IdIn`).
- The browser case's Memberships: `AddMembershipAsync` writes under the Space's session key with the Role's stable code,
  after both Accounts exist (registered through the product).
- The oracle's second Host shares the world's database: the Data Protection key ring is persisted there
  (`PersistedKeyRing`), so the Member's cookie is valid on both Hosts.

## Decisions (open questions scaffolded to the recommended option)

| Q | Recommended option scaffolded | Scaffolds that depend on it |
|---|---|---|
| Q1 | (a) Stopwatch from just before the mutating request to the close / rendered effect | `RevocationTimingTests` theory and oracle (`LiveSessionClause.MeasureAsync`), both Client cases |
| Q2 | (a) two real-Host browser cases with a proxying route | `RevocationLiveSessionTests`, `SyncProxy` |
| Q3 | (a) permanent two-Host oracle on the world's database | `A_second_Host_fails_the_live_session_clause_and_still_discards_the_next_frame` |
| Q4 | (a) separate timing class, own `DisableParallelization` collection, own world | `RevocationTimingTests`, `RevocationTimingCollection` |
| Q5 | (a) each defence alone; no scaffold (a plant plus a summary correction) | none |
| Q6-Q9 | ledger decisions; no scaffold | none |
| Q10 | (a) IL of Host `Spaces`/`Sessions`/`ApiTokens`, the resolver, `ApiTokenStore`, `AccountSessionStore`; sync registry excluded | `AuthorisationStateGateTests` (`ScannedNamespaces`, `ScannedTypes`) |
| Q11 | (a) the ownership offer as the Owner-only probe, the Space read as the read anchor | `GovernedAsFormerOwner` |

Further decisions taken by this run (reversible):

- **D1.** "Nothing sent on the watched socket" is a counter on `SyncSocket` (`SentCount`), captured at the act mark.
- **D2.** The held edit lives on a third connection (see seed constraints).
- **D3.** On the two Role-change rows whose new Role still edits (Admin to Member, Owner to Admin), the AC3 phrase "refused
  as the row's Role dictates" is read as: the reconnect is admitted and the resent text is a new, authorised write at the
  new Role, so it **is** persisted. "Nothing is persisted" holds on the ended connection on every row. Develop confirms or
  reverses this (the story's AC3 text is ambiguous there).
- **D4.** The AC7 gate reads the Host's singleton registrations from `Program.cs` text (top-level statements offer no
  composition method) and the infrastructure's from `AddYelloInfrastructure`; arrays count as mutable.
- **D5.** Revocation timing figures are written to the test output (`LiveSessionClause.Record`), as `TimingRecord` does
  in Isolation; the Isolation type is internal to that project.

## Findings

1. **Dominant: the event helpers have no act boundary.** Every product-driven helper interleaves setup, anchors and the
   mutating request, so neither the 1 s clock (AC2) nor the in-flight change (AC3) has a place to start. One hook,
   `SyncWatch.ActStartingAsync`, serves both; until the helpers call it, both scaffolds fail for that stated reason.
2. **AC7's gate is red today on one field**: `Yello.Host.Sessions.AntiforgeryRequirement::SafeMethods`, a
   `static readonly HashSet<string>` that is never written. It holds no authority, but it is the shape the gate bans.
   Develop decides `FrozenSet` (a one-line product change driven by the gate) or a stated exemption.
3. **AC3's wording conflicts on two rows** (D3): an Admin demoted to Member and an Owner become Admin still hold the
   edit capability, so "refused as the row's Role dictates" admits their resend.
4. **The held edit needs its own replica** (D2); the story's sketch (`HoldUnsentAsync` then `SendHeldAsync` on the writer)
   would make the in-flight change depend on it.

### Existing tests the implementation may touch (amend in the same change, recorded in the Debug Log)

- `RevocationCaseTests.The_very_next_request_on_each_surface_reflects_the_event` - the `SyncEnded` remark ("This theory
  asserts no timing") must be rewritten to what is now asserted (AC2); if develop folds `VerifyHeldEditAsync` into
  `SyncEnded`/`SyncStillServed`, the separate held-edit theory is deleted with a Debug Log note.
- `ActiveSpaceEndpointTests.SyncOrdering.cs:167` - the `:1233` summary correction (Q5).
- `AntiforgeryRequirement` - if develop takes `FrozenSet` for AC7.

## Red phase

Every scaffold whose AC is not implemented is committed skipped with `Skip = "red: AC<n> - <why>"`. Standing gates that
pass today stay active and are listed under Results. The build and the suite stay green.

## Activation order

1. **Client `RevocationLiveSessionTests.A_removal_mid_edit_shows_access_ended_with_the_text_readonly_within_one_second`**
   (riskiest: that `RouteWebSocketAsync` with `ConnectToServer()` composes with the client's socket against the real Host
   and holds `changes` frames, and that the real push renders within 1 s). If the proxy cannot hold, record it and take
   AC4's fallback (keep the flush window open), never a fake. Then the demotion case.
2. **T2's act split**: call `SyncWatch.ActStartingAsync` in each helper; activate
   `RevocationTimingTests.Each_pushed_row_closes_the_watched_connection_within_one_second_of_the_act`; then the poller
   plant (must turn it red); then the 100x burn-in.
3. **AC3**: call `SyncWatch.RemainsAfter` in the six helpers; activate
   `RevocationCaseTests.A_held_edit_never_reaches_the_Space_once_the_event_ends_the_channel`; settle D3.
4. **AC8**: add a Requirements column emitted with `WithTrait`; activate
   `The_token_narrowing_rows_carry_FR_36_and_NFR_2_on_every_surface`; add the one-Token assertion to `GovernedAsMember`
   and `GovernedAsViewer`.
5. **AC7**: settle `SafeMethods`; activate `No_mutable_static_or_singleton_held_state_in_the_authorisation_path`; run
   plant 10 (must turn it and the two Role rows red).

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and
the correction recorded in the Debug Log, not deleted.

## Step 5 - Validation

- Every scaffold compiles; `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- AC7's gate was run unskipped once (skip removed in memory, restored in a `finally`): it failed with exactly
  `AntiforgeryRequirement::SafeMethods`, its stated reason; the oracle passed.
- No new test project, package, container-backed fixture type or engine. Two new class-fixture instances (timing world,
  browser real-Host world), both as the story asks.

## Results

- `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- Revocation, whole project (one run, `artifacts/test-runs/7-8-prove-revocation-on-a-live-session-atdd-revocation.log`):
  53 total, 50 passed, 3 skipped, 0 failed.
  - `RevocationCaseTests`: 51 discovered, 49 passed, 2 skipped. The existing theory now has 45 rows (15 x 3), all passed,
    including the three `REV-OWNERSHIP-TRANSFERRED` rows, which are green today (ownership acceptance already publishes
    the former Owner's `MembershipChanged`): a standing regression gate. Active and green: the raised vacuity guard,
    `No_revocation_row_is_skipped`, `The_pushed_rows_are_the_product_driven_rows_and_include_the_ownership_transfer`.
    Skipped: the AC8 traits fact and the AC3 held-edit theory.
  - `RevocationTimingTests`: 2 discovered, 1 passed (the two-Host oracle: "no close within 1000 ms", then the next frame
    on Host B closed `4403` with nothing stored), 1 skipped (the AC2 theory).
- Client, filtered to `Yello.Tests.Client.RevocationLiveSessionTests`
  (`artifacts/test-runs/7-8-prove-revocation-on-a-live-session-atdd-client.log`): 2 discovered, 2 skipped, 0 failed.
- Architecture, whole suite (`artifacts/test-runs/7-8-prove-revocation-on-a-live-session-atdd-architecture.log`): 650
  total, 649 passed, 1 skipped (the AC7 gate), 0 failed. `AuthorisationStateGateTests`: 2 discovered, 1 passed (oracle),
  1 skipped.
- Full runs: 0.
