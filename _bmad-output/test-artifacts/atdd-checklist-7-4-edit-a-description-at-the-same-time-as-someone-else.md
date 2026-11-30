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
lastSaved: '2026-11-30'
workflowType: 'testarch-atdd'
storyId: '7.4'
storyKey: '7-4-edit-a-description-at-the-same-time-as-someone-else'
storyFile: '_bmad-output/implementation-artifacts/7-4-edit-a-description-at-the-same-time-as-someone-else.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-7-4-edit-a-description-at-the-same-time-as-someone-else.md'
detectedStack: 'fullstack'
generationMode: 'ai-generation'
executionMode: 'sequential (unattended run; every suite shares one build and the Slices engine)'
generatedTestFiles:
  - 'tests/Yello.Tests.Merge/Conformance/StrictAdmission.cs'
  - 'tests/Yello.Tests.Merge/Conformance/MergeCases.StrictAdmission.cs'
  - 'tests/Yello.Tests.Merge/Conformance/StrictAdmissionConformanceTests.cs'
  - 'tests/Yello.Tests.Merge/Properties/WithdrawStepHarnessTests.cs'
  - 'tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.ConcurrentEditing.cs'
  - 'tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ConcurrentEditing.cs'
  - 'tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.EditDeleteRace.cs'
  - 'tests/Yello.Tests.Slices/Sync/DescriptionConvergenceTimingTests.cs'
  - 'tests/Yello.Tests.Slices/Sync/DescriptionConvergenceTimingTests.Remote.cs'
  - 'tests/Yello.Tests.Architecture/DesignFoundationGateTests.DescriptionMotion.cs'
  - 'tests/Yello.Tests.Architecture/ConcurrentEditingContractGateTests.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.ConcurrentEditing.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorBudgetTests.cs'
  - 'tests/Yello.Tests.Client/FakeSyncHub.cs'
  - 'tests/Yello.Tests.Client/FakeYelloApi.TaskDeleted.cs'
inputDocuments:
  - '_bmad-output/implementation-artifacts/7-4-edit-a-description-at-the-same-time-as-someone-else.md'
  - '_bmad-output/implementation-artifacts/deferred-work.md'
  - '_bmad-output/test-artifacts/atdd-checklist-7-3-the-sync-channel-that-carries-no-authority.md'
  - '_bmad-output/test-artifacts/test-design-qa.md'
  - 'tests/TESTING-CONVENTIONS.md'
  - '_bmad/tea/config.yaml'
---

# ATDD Checklist - Epic 7, Story 7.4: Edit a description at the same time as someone else

## Story summary

As two people working on the same Task, I want both our edits to survive without either of us being asked to resolve
anything, so that concurrent editing is the normal case rather than an error to be reported. Requirements: **FR-31**,
**FR-23** (session-termination clause), **AR-20 / AD-11**, **NFR-3**, **NFR-4**, with AD-8, AD-12..14, AD-19, AD-20 and the
test-design ids P-7, P-6, M-10, V-12, M-1/M-2 (full stack), R15.

## Step 1 - Preflight

- **Stack:** `fullstack`: .NET 10 Host, Blazor WebAssembly client, xunit.v3 4.0.0, Testcontainers SQL Server 2025,
  Playwright for .NET 1.62.0. `tests/TESTING-CONVENTIONS.md` is the authority.
- **Story:** `ready-for-dev`, AC1-AC11, Q1-Q11 (none [LEE] unless a budget is missed). Every scaffold follows each question's
  recommended option (a).
- **No progress file existed** for this story, so this run is Create.
- **TEA flags:** `tea_use_playwright_utils: false`, `tea_use_pactjs_utils: false`, `tea_pact_mcp: none`,
  `tea_browser_automation: auto`. No `project-context.md`. The knowledge fragments are TypeScript-oriented; the conventions
  file and the 7.3 scaffolds were the working references.
- **Harness reused:**
  - Slices: partials of `ActiveSpaceEndpointTests` (its sync world, `JoinedEditorAsync`, `HoldTheDeletionAsync`,
    `RefusalsOfAsync`, `MadePresentAsync`) and `TaskEndpointTests` (its database; `TaskDescriptionSliceWire`, `DeleteWire`,
    `TaskEditWire`, `TaskWire.WaitUntilBlockedOnALockAsync`).
  - Merge: `Candidate`, `Network`, `Port`, the conformance-case pattern, `InterleavingHarness.Generate`.
  - Architecture: partial of `DesignFoundationGateTests` (`CssCorpus`, `MotionProperties`, `IsNoneValue`, `AssertNoProblems`).
  - Client: partial of `DescriptionEditorTests` and `FakeYelloApi`; `BrowserTimingCollection`; `ClientSurfaceFixture`.
- **Decision (recorded): one new container-backed class.** `tests/Yello.Tests.Slices/Sync/DescriptionConvergenceTimingTests`
  in a new `SyncTimingCollection` (`DisableParallelization`). The story puts the 10-editor case and P-6's server half in a
  `DisableParallelization` collection; `ActiveSpaceEndpointTests` is in none and its partials cannot join one, and the
  existing timed classes are tiered (`EnvelopeLoadTests` is Weekly at class level). It is one more database on the Slices
  suite's one engine, not another engine.

## Step 2 - Generation mode

AI generation from the story and documentation. No recording mode: the frame, route, hub and client behaviour do not exist.
Every new contract member is reached through a stand-in until it exists:

| Stand-in | Where | Replace with |
|---|---|---|
| `StrictAdmission.Admit`, `.MissingDependency`, `.ImplausibleIdentity` (reflection) | `Merge/Conformance/StrictAdmission.cs` | `ITextReplica.Admit`, the two `ChangeAdmission` values; delete the file |
| `StrictAdmission.IdentityAllowance = 1 << 20` | same | the port's recorded constant |
| `"task-deleted"` literal | `ActiveSpaceEndpointTests.ConcurrentEditing.cs`, `FakeYelloApi.TaskDeleted.cs` | `SyncFrameTypes.TaskDeleted` |
| `StateOf(spaceId, taskId)` = plain read path + `/state` | `TaskEndpointTests.ConcurrentEditing.cs` | `TaskRoutes.DescriptionStateOf` |
| reflection on `SyncFrameTypes.TaskDeleted`, `TaskDeletedFrame`, `TaskRoutes.DescriptionState` | `ConcurrentEditingContractGateTests.cs` | direct references |
| `FakeSyncHub` (every routing or editing member throws "not built yet") | `Client/FakeSyncHub.cs` | the hub (AC10) |

## Step 3 - Test strategy

| AC | Level | Scaffold | Priority | Today |
|---|---|---|---|---|
| AC3 (P-7, R15) | Browser, Nightly, Explicit | `DescriptionEditorBudgetTests.A_local_keystroke_paints_within_one_frame_at_the_working_size` | P1 | red (skipped) - **riskiest, measure first** |
| AC5 | Merge | `StrictAdmissionConformanceTests`: anchored-on-absent, delete-of-absent, dependent-of-refused, jump over allowance, jump at allowance, refused-then-withdrawn not resurrected | P0 | red (6) |
| AC5 | Merge | `A_waiting_own_change_can_be_withdrawn_and_stays_withdrawn` | P0 | red |
| AC5 | Merge | `Apply_still_holds_a_change_until_what_it_builds_on_arrives` | P0 | **green, active** |
| AC5 | Merge | `WithdrawStepHarnessTests.The_sessions_the_PR_run_explores_include_withdrawals` | P0 | red |
| AC5 | Slices (REST) | `A_change_built_on_a_change_the_server_refused_is_refused_too_and_nothing_is_appended` | P0 | red |
| AC5 | Slices (REST) | `A_change_posted_under_another_Accounts_origin_is_refused_and_the_origins_author_continues` | P0 | red |
| AC5 | Slices (channel) | `A_change_sent_under_another_editors_identity_is_refused_and_that_editor_continues` | P0 | red |
| AC5 | Slices (schema) | `The_origin_binding_is_a_Space_scoped_table_keyed_by_Task_and_origin_under_the_Space_policy` | P0 | red |
| AC2 | Slices (channel) | `A_resent_batch_is_answered_and_relayed_to_nobody` | P0 | red |
| AC1 | Slices (channel) | `Concurrent_edits_to_different_regions_both_survive_and_every_copy_agrees` | P0 | **green, active** |
| AC1 | Slices (channel) | `Concurrent_edits_over_the_same_region_converge_to_the_persisted_text` | P0 | **green, active** |
| AC1 (NFR-4) | Slices, `SyncTimingCollection` | `DescriptionConvergenceTimingTests.Ten_editors_typing_at_once_converge_to_the_projection_within_two_seconds` | P1 | **green, active** |
| AC3 (P-6 server half) | Slices, Nightly, Explicit | `A_change_reaches_another_editors_socket_within_the_remote_budget_at_p95` | P1 | **green-capable, Explicit** (run once: p95 53.5 ms) |
| AC6 | Slices (channel) | `Deleting_the_Task_or_its_Project_tells_every_editor_and_keeps_their_connections` (task, project) | P1 | red |
| AC6 | Slices (race) | `A_deletion_queued_behind_an_in_flight_change_lets_the_change_answer_first` | P1 | red |
| AC6 | Slices (race) | `A_change_that_meets_its_held_Task_gone_is_answered_task_deleted_not_refused` | P1 | red |
| AC6 | Arch | `ConcurrentEditingContractGateTests.The_task_deleted_frame_is_declared_and_carries_only_the_Task` | P1 | red |
| AC7 | Slices (channel) | `A_bulk_move_of_the_Tasks_Status_keeps_the_editing_lease` | P1 | **green, active** |
| AC8 | Slices (REST) | `A_Viewer_reads_the_text_alone_and_only_an_editing_Role_reads_the_state` | P0 | red |
| AC8 | Arch | `Join_is_equivalent_to_the_state_route_and_changes_to_the_change_route` | P1 | red |
| AC9 | Slices (race) | `TaskEndpointTests.An_attribute_edit_queued_at_its_update_behind_a_deletion_answers_404` (title, dueDate) | P2 | red |
| AC9 | Slices (race) | `ActiveSpaceEndpointTests.A_Task_edit_queued_behind_its_Spaces_deletion_answers_the_boundary_404` | P2 | red |
| AC3 | Arch | `Nothing_in_the_description_region_transitions_or_animates` | P1 | **green, active** |
| AC3 | Arch | `The_description_motion_scan_reports_a_planted_transition_and_animation` (in-memory plant) | P1 | **green, active** |
| AC3 | Browser | `A_remote_arrival_changes_the_value_in_place_with_no_class_toggled` | P1 | **green, active** |
| AC4 | Browser | `An_edit_the_field_holds_when_a_change_arrives_is_kept_and_the_caret_stays_after_it` | P0 | red |
| AC4 | Browser | `A_rejected_input_leaves_no_character_in_the_field` | P0 | red |
| AC4, AC10 | Browser (hub) | `Typing_while_a_batch_is_out_keeps_the_caret_on_its_character_when_the_answer_carries_another_editors_change` | P0 | red |
| AC5 | Browser | `A_200000_character_paste_is_admitted_in_full` | P1 | red |
| AC6 | Browser | `A_deleted_Task_is_stated_in_the_region_and_the_unsent_text_is_kept` | P1 | red |
| AC1, AC10 | Browser (hub) | `Two_pages_editing_one_Task_at_once_end_with_the_same_text` | P0 | red |
| AC7 (M-10), AC10 | Browser (hub) | `Two_people_editing_at_once_meet_no_prompt_lock_or_stale_warning` (DOM plant removed in `finally`) | P1 | red |
| AC3 (P-6 browser half), AC10 | Browser (hub), Nightly, Explicit | `A_keystroke_on_one_page_paints_on_another_within_the_remote_budget_at_p95` | P1 | red (skipped) |

**Not scaffolded (the develop phase's), with the reason:**
- **The freed editors-per-Task place after a deletion (AC6 "an 11th join after nine more succeeds").** Over the wire it cannot
  be observed: the Task is gone, so any `join` of it is `refused not-available`. Assert it in `SyncLeaseRegistryTests`
  (`EndTask` releases the place).
- **The 1205 victim of the lost-Space classifier (AC9).** No deterministic wire seam is known: under RCSI the edit holds no lock
  the test can make the deletion wait on. Unit-test the classifier, or record a seam if the dev phase finds one.
- **The flush window itself (AC3).** Its observable effect is the P-6 figure; the 7.2/7.3 frame-count cases are updated to the
  new policy in the same change, as the story says.
- **Isolation rows for the state route and the origin table, the REST contract snapshot, `Requirement` traits on 7.3's Viewer
  channel cases (AC8), `TaskDeletedWhileEditing` in every locale, the spine and conventions notes (AC11):** existing gates force
  each, and none can be stated before the member exists without duplicating them.
- **A `join` of a missing Task stays `refused not-available`:** 7.3's foreign-Task case already holds it.

### Red phase

Every scaffold whose AC is not implemented is committed skipped with `Skip = "red: AC<n> - <why>"`. Eight pass today and stay
active as standing regression gates (marked above); the Explicit P-6 server half also passes. Tiered cases carry `Explicit = true` (`Every_tiered_test_is_Explicit`).

## Step 4 - Generated scaffolds

| File | Cases | Skipped | Active |
|---|---|---|---|
| `Merge/Conformance/StrictAdmissionConformanceTests.cs` (+ `MergeCases.StrictAdmission.cs`, `StrictAdmission.cs`) | 8 | 7 | 1 |
| `Merge/Properties/WithdrawStepHarnessTests.cs` | 1 | 1 | 0 |
| `Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.ConcurrentEditing.cs` | 9 methods (10 rows) | 6 | 3 |
| `Slices/Tasks/TaskEndpointTests.ConcurrentEditing.cs` | 4 | 4 | 0 |
| `Slices/Tasks/TaskEndpointTests.EditDeleteRace.cs` | 1 method (2 rows) | 1 | 0 |
| `Slices/Sync/DescriptionConvergenceTimingTests.cs` (+ `.Remote.cs`) | 2 | 0 | 1 + 1 Explicit |
| `Architecture/DesignFoundationGateTests.DescriptionMotion.cs` | 2 | 0 | 2 |
| `Architecture/ConcurrentEditingContractGateTests.cs` | 2 | 2 | 0 |
| `Client/DescriptionEditorTests.ConcurrentEditing.cs` | 8 | 7 | 1 |
| `Client/DescriptionEditorBudgetTests.cs` | 2 | 2 (both Explicit) | 0 |

**Supporting files:** `Client/FakeSyncHub.cs` (the hub's surface; every routing or editing member throws "not built yet", so a
hub case is red for that reason and never vacuous); `Client/FakeYelloApi.TaskDeleted.cs` (`SendTaskDeleted`: a real
`task-deleted` frame to the page's lease, lease released, socket kept).

### Seed and schema constraints checked

- `SyncWorldAsync` as in 7.3: Space, one Owner Membership (`UX_Membership_SpaceId_Owner`), one `StatusDefinition`; Tasks made
  through the product satisfy `(SpaceId, StatusId)` and `(SpaceId, ProjectId)`. The third Member is an Account the product
  registered, added once (`AK_Membership_SpaceId_AccountId`).
- `TaskWire.AddMemberAsync` adds each REST Member once per Space, for registered Accounts.
- Every `TaskDescriptionChange` row is written by the product, so `(SpaceId, TaskId) -> Task` (CASCADE) and
  `AuthorAccountId -> Account` hold. No raw insert into the log or the origin table anywhere.
- The bulk move names the Space's one `StatusDefinition` (read with `TaskWire.StatusesAsync`) and a Project created through
  the product in the same Space (`FK_Task_Project_SpaceId_ProjectId`, composite).
- The races' only SQL writes are the product's own shapes under the Space's key: `DELETE dbo.[Task]` through the FILTER
  predicate on a row the test holds `UPDLOCK, HOLDLOCK, INDEX(1)` (`DeleteWire.HoldTaskRowAsync`), and `HoldTheDeletionAsync`
  (the Projects-per-Space application lock, then `DELETE dbo.[Space]`, cascades doing the rest).
- The origin-table schema case reads `sys` catalogues only.

### Findings recorded while writing the scaffolds

- **Four ACs are already green before 7.4's code:** AC1's two-region cases, the 10-editor NFR-4 case and AC7's bulk move pass
  against 7.3's server; the in-place arrival passes against today's editor. They stay active: strict admission, the relay
  change, the deletion end and the synchronous field write must not break them.
- **P-6 server half baseline:** `changes` sent to `arrived` received over loopback, n=100: p50 42.2 ms, p95 53.5 ms, max
  72.9 ms (warm, local engine). Well under the ~100 ms the dominant finding needs, so the flush policy decides the budget.
- **The allowance boundary needs a convention.** The cases define the advance as the change's first new identity minus the
  highest the receiver holds: `allowance - 1` withdrawn characters is admitted, `allowance` is refused. If the port counts
  differently, correct both cases together and record it.
- **The strict-admission jump cases insert 2^20 characters** (about 1.5 s each); keep them in the PR stage unless the Merge
  suite's time says otherwise.
- **The REST origin forgery is an exact copy of the owner's editor**, so its change is well formed and placeable: only the
  binding can refuse it, and admitted it takes the identity the owner's next change needs (today: forged admitted, real one
  refused as colliding).
- **The plain read keeps `state` today**, and many Slices and Isolation cases bootstrap an editor from it (`EditorFrom(read)`,
  `ReadAnswerMembers`). AC8 turns them red; move them to the state route in the same change.

### Existing gates the implementation will turn red (amend them deliberately, in the same change)

- `SyncChannelGateTests.The_frame_vocabulary_is_exactly_the_contracts` and `Every_frame_serialises_to_its_locked_shape`
  (the `task-deleted` frame).
- `TaskEndpointTests` read cases asserting `["state", "text", "version"]`, and every `EditorFrom(read)` bootstrap (AC8).
- Isolation route gap gate and `SyncCases` catalogue (new state route; `join` remapped); GATE-003 at review.
- REST contract snapshot; `LocalisationGateTests` (`TaskDeletedWhileEditing` in every locale).
- `DescriptionEditorTests` frame-count cases (flush window replaces `IdlePause`/`OldestWait`).
- `LastWriterWinsFalsificationTests` stops compiling until the double implements `Admit`.
- Must stay green unchanged: `MergePortGateTests`, the timer and polling gates, the description one-writer gate.

## Step 5 - Validation

- Prerequisites: clear ACs, framework configured, environment available (Rancher Docker 29.9.2 ready).
- Every scaffold compiles (0 warnings, 0 errors); every red scaffold is skipped with its AC; no placeholder assertion.
- The eight Merge red cases were activated once and fail for the stated reasons (`ChangeAdmission declares no
  MissingDependency yet.`, `... ImplausibleIdentity yet.`, `ITextReplica declares no Admit(TextChange) yet.`, the waiting
  withdraw `Expected "t", Actual "tm"`, the harness `WithdrawStep` not found), then restored from saved content in a `finally`.
- The five candidate-green cases were activated, run and kept active (all passed).
- No CLI browser session was opened; the one stray TRX report was removed.

### Activation order (riskiest assumption first)

1. **P-7, local 16 ms (R15):** `A_local_keystroke_paints_within_one_frame_at_the_working_size`, against today's editor, before
   anything changes (story T1). A miss after the render-granularity lever is a [LEE] stop.
2. **Merge strict admission:** the seven `StrictAdmissionConformanceTests` red cases, then `WithdrawStepHarnessTests`; delete
   `StrictAdmission.cs` once the port declares the members.
3. **Server admission and relay:** REST dependents, `A_resent_batch_is_answered_and_relayed_to_nobody`, the origin schema case,
   then both origin-binding cases.
4. **Deletion end:** the `task-deleted` contract gate, the Task/Project theory, the queued-change and gone-Task races.
5. **Client:** the two AC4 single-page cases, the paste, the deletion statement.
6. **Viewer and state route:** the REST case, then the catalogue gate.
7. **Races:** the attribute-edit theory, then the Space-deletion edit.
8. **Hub (AC10):** build `FakeSyncHub`, then the caret, two-page and M-10 cases, then P-6's browser half; run P-6's server
   half once and record both figures.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and the correction recorded in the Debug Log, not deleted.

## Results of this run

- **Build:** `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- **Architecture, whole suite:** 618 total, 616 passed, 2 skipped, 0 failed. New: `ConcurrentEditingContractGateTests`
  2 discovered, 2 skipped; motion gate and plant 2 discovered, 2 passed.
- **Merge:** `StrictAdmissionConformanceTests` 8 discovered, 1 passed, 7 skipped; `WithdrawStepHarnessTests` 1 discovered,
  1 skipped.
- **Slices,** `--filter-method` on the 14 new methods: 14 discovered, 3 passed, 11 skipped, 0 failed;
  `DescriptionConvergenceTimingTests` 2 discovered, 1 passed, 1 not run (Explicit; run once on its own: passed).
- **Client,** `--filter-method` on the 8 new methods: 8 discovered, 1 passed, 7 skipped; `DescriptionEditorBudgetTests`
  2 discovered, 2 skipped (Explicit).
- **Isolation:** no new class.
- No full run (ATDD policy).

**Next workflow:** `bmad-dev-story`.
