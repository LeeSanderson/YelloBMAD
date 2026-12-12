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
storyId: '7.6'
storyKey: '7-6-reconcile-after-a-disconnection'
storyFile: '_bmad-output/implementation-artifacts/7-6-reconcile-after-a-disconnection.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-7-6-reconcile-after-a-disconnection.md'
detectedStack: 'fullstack'
generationMode: 'ai-generation'
executionMode: 'sequential (unattended run; every suite shares one build and the Slices engine)'
generatedTestFiles:
  - 'tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Reconnect.cs'
  - 'tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.Reconnect.cs'
  - 'tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.cs (made partial)'
  - 'tests/Yello.Tests.Architecture/ReconnectionContractGateTests.cs'
  - 'tests/Yello.Tests.Architecture/ReconnectionClientGateTests.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.Reconnect.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.BoardReconnect.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.Unreachable.cs'
  - 'tests/Yello.Tests.Client/FakeYelloApi.Sync.cs (drop, keep-down, close-next, pings, raw, tasks-changed, not-available join, rejoin identity)'
  - 'tests/Yello.Tests.Client/FakeSyncHub.cs (Drop, KeepDown/BringUp, TasksChanged, RelayAheadOfItsCause, refuse-all and fail-next batch, rejoin identity)'
  - 'tests/Yello.Tests.Shared/SyncWire.cs (Rejoin, TasksChangedType, TaskIdsIn)'
  - 'tests/Yello.Tests.Isolation/IsolationCases.Sync.cs (1 row pending until 7.6)'
  - 'tests/Yello.Tests.Isolation/SyncCases.cs (TasksChangedStaysInItsSpace expectation)'
inputDocuments:
  - '_bmad-output/implementation-artifacts/7-6-reconcile-after-a-disconnection.md'
  - '_bmad-output/test-artifacts/atdd-checklist-7-5-see-who-else-is-here.md'
  - '_bmad-output/test-artifacts/test-design-qa.md'
  - '_bmad-output/test-artifacts/test-design-architecture.md'
  - '_bmad-output/planning-artifacts/epics.md'
  - '_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md'
  - '_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md'
  - '_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md'
  - 'tests/TESTING-CONVENTIONS.md'
  - '_bmad/tea/config.yaml'
---

# ATDD Checklist - Epic 7, Story 7.6: Reconcile after a disconnection

## Story summary

As someone editing a Task, I want my changes kept and reconciled when my connection drops, so that a lost
connection never loses work. Requirements: **FR-33**, **NFR-4** (M-6/M-7/M-8 INT), **UX-DR35**, **UX-DR38**, with
FR-31, FR-32, NFR-3, NFR-8, NFR-9, AD-3, AD-7, AD-10, AD-11, AD-12, I-2, I-16, X-7 and X-9. Eleven ACs: the
connection state and silence deadline (AC1), the disconnected banner (AC2), the scoped, purged buffer (AC3), the
rejoin with the held identity (AC4), reconciliation and divergence (AC5), the 5-minute window and Try again (AC6),
the Board/List notice and Refresh (AC7), `tasks-changed` and its debounced summary (AC8), channel robustness (AC9),
"could not be reached" versus "Not available." (AC10), and the fakes' controls (AC11).

## Step 1 - Preflight

- Story status `ready-for-dev`, ACs testable. No progress file existed for this story: Create mode.
- Stack: fullstack (.NET 10 Host + Blazor WebAssembly client). Frameworks in place: xunit.v3, Testcontainers SQL
  Server (Slices, Isolation, Client), Playwright for .NET (Client), Mono.Cecil (Architecture).
- `tea_use_playwright_utils: false`; no `project-context.md`. Planning inputs were loaded from the paths the
  orchestrator gave, since the skill's globs miss the dated run folders.
- Existing harness reused: `ActiveSpaceEndpointTests` sync world (`SyncWorldAsync`, `JoinedEditorAsync`), the
  private registry harness in `SyncLeaseRegistryTests`, `SyncWire`, `FakeYelloApi` (+ `.Sync`, `.RoleHeader` held
  reads), `FakeSyncHub`, `KeyboardHarness` announcement recorder, `IsolationCases.Sync` with `OwnerOfTwoAsync`.

## Step 2 - Generation mode and stand-ins

AI generation from the story and documents; no recording. The contract for the rejoin and for `tasks-changed` does
not exist yet, so these stand-ins are the only places that name it. **Develop replaces each with the real member.**

| Stand-in | Where | Replace with |
|---|---|---|
| `SyncWire.Rejoin(taskId, replicaId, version)` literal JSON (`replicaId`, base64 `version`) | `tests/Yello.Tests.Shared/SyncWire.cs` | serialisation of the widened `JoinFrame` |
| `SyncWire.TasksChangedType => "tasks-changed"`, `SyncWire.TaskIdsIn` reads `taskIds` | same | `SyncFrameTypes.TasksChanged`, `TasksChangedFrame` |
| Reflection on `SyncFrameTypes.TasksChanged`, `TasksChangedFrame`, `JoinFrame.ReplicaId`/`Version` | `ReconnectionContractGateTests` | direct references once they compile |
| `SyncOptions` property `OutboxCapacity` set by reflection | `SyncLeaseRegistryTests.Reconnect.cs` (flood case) | the real option name |
| Fake `tasks-changed` literal (`SendTasksChanged`, hub `TasksChanged`) | `FakeYelloApi.Sync.cs`, `FakeSyncHub.cs` | `TasksChangedFrame` |
| Fake drop = close code `1001`, no reason (`FakeYelloApi.DroppedCode`) | fakes | keep unless the client treats 1001 specially |
| Copy constants (Q7 recommended wording) | the three `DescriptionEditorTests.*` partials | the strings in `ClientCopy.resx` |

## Step 3 - Strategy

Levels follow TESTING-CONVENTIONS and the test design: Host behaviour in Slices (on the existing classes'
databases), isolation in the catalogue, contract and client structure in Architecture, user-visible behaviour in the
Client browser suite (as partials of `DescriptionEditorTests`, so no new browser fixture class and no new engine).

| AC | Scenario | Level | Priority | Today |
|---|---|---|---|---|
| AC4 | Rejoin with held identity reuses it, binds no origin row | Slices | P0 | red |
| AC4/AC6 | Rejoin under another Account's identity refused as unknown, binds nothing | Slices | P0 | red |
| AC4 (M-7) | Others' gap changes reach the rejoined editor without typing | Slices | P0 | red |
| AC5 (M-6) | 5-minute gap, 1,500 changes per editor, no loss and no duplication | Slices | P0 | red |
| AC6 (M-8) | Rejoin after the gap answered with the failure the gap left (bound / deleted) | Slices | P0 | **green** |
| AC8 | Board-visible write sends `tasks-changed` to every connection of its Space (4 rows) | Slices | P0 | red |
| AC8 | Description append and refused write send none | Slices | P1 | red |
| AC8 | `tasks-changed` never crosses Spaces of one Account | Slices + Isolation | P0 | red / pending |
| AC8 (NFR-6) | Fan-out logs no title | Slices | P1 | red |
| AC9 | Relay during a pending lease delivered on reissue | Slices | P1 | red |
| AC9 | Relay during a pending lease discarded when the lease ends | Slices | P1 | **green** |
| AC9 | Connection accepted after stopping closed `restarting` | Slices | P2 | red |
| AC9 | Flooding peer closed `restarting` at outbox capacity | Slices | P1 | red |
| AC8/AC4 | Contract: `tasks-changed` outbound-only, ids only; join identity optional | Architecture | P0 | red |
| AC2 | Disconnected copy externalised exactly; connectivity copy bans promises/alarms | Architecture | P1 | red (+ green oracle) |
| AC3 | Scoped holder of the replicas, purged with Space and Session, no static replica | Architecture | P0 | red |
| AC2 | Banner past grace, non-modal, typing continues | Client | P1 | red |
| AC2 | Banner said once; "sent" said only after the answer | Client | P1 | red |
| AC3 | Panel close while down keeps the text, sent once on reconnect | Client | P1 | red |
| AC3 | Space switch while down empties the buffer | Client | P1 | red |
| AC4 (M-7) | Two pages converge after one drops; each run once | Client | P0 | red |
| AC6 (M-8) | Window runs out: failure, text selectable, attempts stop, Try again | Client | P0 | red |
| AC5 (M-8) | Rejoin refused at the bound: failure, text kept | Client | P0 | red |
| AC5 | Task deleted during the gap: deleted state with the unsent text | Client | P0 | red |
| AC5 | Buffered change refused after reconnect: failure, text kept | Client | P0 | red |
| AC5 | Undeliverable change re-bootstraps and keeps pending text | Client | P0 | red |
| AC5 | 4403 during reconnect: nothing resent, not the failure state | Client | P0 | red |
| AC4/AC9 | Unanswered batch resent by the reconnect, stored once | Client | P1 | red |
| AC1 | Silence past the deadline after a ping reconnects | Client | P1 | red |
| AC9 | Hidden tab says absent, visible says present | Client | P2 | red |
| AC9 | Non-object frame skipped; reconnect loop survives | Client | P2 | red |
| AC7 | Board notice while down; Refresh after reconnect, never automatic | Client | P1 | red |
| AC7 | Presence hidden while down; slow reconnect never says "Only you here" | Client | P1 | red |
| AC8 | Five remote changes: one "5 Tasks changed" summary, said once | Client | P1 | red |
| AC8 | Own edit produces no summary | Client | P1 | red |
| AC10 | Board 503 / malformed: "Yello could not be reached." + Try again | Client | P2 | red |
| AC10 | Board 404 still "Not available." (control) | Client | P2 | **green** |
| AC10 | Description read failure: "could not be read", not "No description." | Client | P2 | red |

### Not scaffolded (develop's, with reason)

- Discarding the buffer when the Session key changes (sign-in as someone else): covered structurally by the AC3
  Architecture gate (SessionState purge); a browser case needs a sign-out flow the fakes do not model yet.
- Backoff reset after `welcome`, the `offline` event, and the generation guard: timing internals with no observable
  difference a fake can force deterministically; develop unit-tests them where they land.
- List View mirrors of the AC7/AC8 Board cases: same component path; develop adds one List case when the notice is
  shared.
- 4409 reconnects at once: the existing restarting-close case already covers an immediate reconnect; develop adds a
  4409 row to it.

## Red phase

Every scaffold whose AC is not implemented is committed skipped with `Skip = "red: AC<n> - <why>"`. The three
green cases stay active as standing regression gates. The build and the suite stay green.

## Step 4 - Files

| File | Cases | ACs | Today |
|---|---|---|---|
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Reconnect.cs` | 8 facts + 4-row theory skipped; 2-row theory active | AC4, AC5, AC6, AC8 | M-8 theory green |
| `tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.Reconnect.cs` | 3 skipped, 1 active | AC9 | discard case green |
| `tests/Yello.Tests.Isolation/IsolationCases.Sync.cs` | 1 row, pending until 7.6 | AC8 | pending |
| `tests/Yello.Tests.Architecture/ReconnectionContractGateTests.cs` | 2 skipped | AC4, AC8 | red |
| `tests/Yello.Tests.Architecture/ReconnectionClientGateTests.cs` | 2 skipped, 1 active oracle | AC2, AC3 | oracle green |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Reconnect.cs` | 15 skipped | AC1-AC6, AC9 | red |
| `tests/Yello.Tests.Client/DescriptionEditorTests.BoardReconnect.cs` | 4 skipped | AC7, AC8 | red |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Unreachable.cs` | 2-row theory + 1 fact skipped; 1 active | AC10 | 404 control green |

Fake additions (AC11) are additive; no existing case changes behaviour: `FakeYelloApi.Sync` gains `DropSync`,
`KeepSyncDown`, `CloseTheNextSocket`, `AnswerPings`, `SendRawSync`, `SendTasksChanged`,
`RefuseTheNextJoinAsNotAvailable` and honours a rejoin's `replicaId`; `FakeSyncHub` gains `Drop`, `KeepDown` /
`BringUp` (pages tracked per peer), `TasksChanged`, `RelayAheadOfItsCause`, `RefuseEveryChangeInTheNextBatch`,
`FailTheNextBatch` and honours a rejoin's `replicaId`.

### Seed constraints checked

- `TaskDescriptionOrigin`: PK `(SpaceId, TaskId, Origin)`, `FK_TaskDescriptionOrigin_Account_AccountId`,
  `FK_TaskDescriptionOrigin_Task_SpaceId_TaskId` (cascade). The Slices cases bind origins only through the product's
  `join` and count rows under `OpenForSpaceAsync`, so RLS and both FKs are satisfied by construction.
- Tasks, Projects and Memberships are created through the product (`TaskThroughTheProductAsync`,
  `NamedProjectAsync`, `SeedAssignableSpaceAsync`), never inserted raw.
- M-6 workload stays under `TaskDescriptionWire.MaximumChangesPerBatch = 256` per frame.
- The isolation row uses `OwnerOfTwoAsync("Tc")`, one Account owning two Spaces, so the other-Space socket is the
  same Account (I-16), not another tenant.

## Findings

1. **Dominant: the Board summary has no source.** Nothing publishes `tasks-changed`; the isolation surface of the
   new fan-out (I-2, I-16) is the riskiest assumption and is tested first.
2. The Host already drops relays while a lease is pending (`SyncConnection.Relay`); a relay whose lease ends must
   stay discarded (green gate), one whose lease is reissued must be delivered (red).
3. `SyncOutbox` is unbounded: a peer that never reads grows memory without limit.
4. The M-8 Host answers (bound reached, not-available after delete) already exist: the client is what drops them.
5. The client's replica lives in `DescriptionEditor` (the AC3 gate lists it as today's only holder), so closing the
   panel discards unsent text.

### Existing gates the implementation will turn red (amend in the same change)

- `SyncChannelGateTests` vocabulary and locked frame shapes (new `tasks-changed`, widened `join`).
- `LocalisationGateTests` (new resx keys) - add them in every culture file.
- The pending isolation row: GATE-003 fails once 7.6 reaches review with the row still pending; activate it.
- `DescriptionEditorTests.Sync` `A_restarting_close_reconnects_rejoins_and_shows_nothing_new`: revise per Q4 if the
  rejoin now offers its identity.

## Step 5 - Validation

- Every scaffold compiles; `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- Architecture red cases were activated once (original content saved and restored in a `finally`) and each failed
  for its stated reason: "SyncFrameTypes declares no TasksChanged yet.", "JoinFrame declares no ReplicaId yet.",
  the resx holds no Disconnected copy, and "No scoped client service holds the description replicas…" naming
  `DescriptionEditor`.
- No new test project, package or container-backed class.

## Activation order

1. Isolation row `ISO-SYNC-TASKS-CHANGED-OWN-OTHER-SPACE` with Slices `Tasks_changed_in_one_Space_never_reaches…`
   (riskiest: the new fan-out's Space boundary).
2. `ReconnectionContractGateTests` (contract), then Slices AC8 fan-out cases and the NFR-6 log case.
3. Slices rejoin identity (AC4), the foreign-identity refusal, M-7, then M-6.
4. `SyncLeaseRegistryTests.Reconnect` (AC9 Host robustness).
5. `ReconnectionClientGateTests` (buffer shape, copy), then the Client `Reconnect` partial top to bottom.
6. Client `BoardReconnect`, then `Unreachable`.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is
corrected and the correction recorded in the Debug Log, not deleted.

## Results

- `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- Architecture, whole suite: 636 total, 632 passed, 4 skipped (the new red cases), 0 failed.
- Slices, filtered to the new methods: 14 discovered, 11 skipped, 3 passed, 0 failed.
  - `ActiveSpaceEndpointTests`: 8 skipped; 2 passed (the M-8 theory rows).
  - `SyncLeaseRegistryTests`: 3 skipped; 1 passed (the discard case).
- Isolation `IsolationCaseListTests` with the new pending row: 17/17 passed.
- Client, filtered to the new methods: 22 discovered, 21 skipped, 1 passed (the 404 control), 0 failed.
- Full runs: 0.
