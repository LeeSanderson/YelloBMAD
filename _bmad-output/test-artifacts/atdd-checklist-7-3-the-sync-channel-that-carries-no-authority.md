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
lastSaved: '2026-11-29'
workflowType: 'testarch-atdd'
storyId: '7.3'
storyKey: '7-3-the-sync-channel-that-carries-no-authority'
storyFile: '_bmad-output/implementation-artifacts/7-3-the-sync-channel-that-carries-no-authority.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-7-3-the-sync-channel-that-carries-no-authority.md'
detectedStack: 'fullstack'
generationMode: 'ai-generation'
executionMode: 'sequential (unattended run; every suite shares the SyncWire stand-ins and one build)'
generatedTestFiles:
  - 'tests/Yello.Tests.Shared/SyncWire.cs'
  - 'tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync.cs'
  - 'tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.SyncOrdering.cs'
  - 'tests/Yello.Tests.Slices/Boards/EnvelopeLoadTests.Locality.cs'
  - 'tests/Yello.Tests.Merge/Conformance/MergeCases.Identity.cs'
  - 'tests/Yello.Tests.Merge/Conformance/IdentityConformanceTests.cs'
  - 'tests/Yello.Tests.Architecture/SyncChannelGateTests.cs'
  - 'tests/Yello.Tests.Architecture/ClientStaticStateGateTests.Sync.cs'
  - 'tests/Yello.Tests.Isolation/SyncSurfaceTests.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.Sync.cs'
  - 'tests/Yello.Tests.Client/FakeYelloApi.Sync.cs'
inputDocuments:
  - '_bmad-output/implementation-artifacts/7-3-the-sync-channel-that-carries-no-authority.md'
  - '_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md'
  - '_bmad-output/planning-artifacts/epics.md'
  - '_bmad-output/test-artifacts/test-design-architecture.md'
  - '_bmad-output/test-artifacts/test-design-qa.md'
  - '_bmad-output/test-artifacts/atdd-checklist-7-2-a-task-has-a-description-stored-as-an-append-only-log.md'
  - 'tests/TESTING-CONVENTIONS.md'
  - '_bmad/tea/config.yaml'
---

# ATDD Checklist - Epic 7, Story 7.3: The sync channel that carries no authority

## Story summary

As the operator, I want the real-time channel to authorise every frame rather than authorising once at connect, so that a
permission change can take effect on an open session at all. Requirements: **AR-15 / AD-8**, **AR-17 / AD-14**, **AR-30**,
**NFR-2** (channel half), **NFR-8** (10-editor bound), **UX-DR35**, with AD-9/AR-16, AD-10, AD-11..13, AD-1/3/4/20, AD-19,
AD-25, and the test-design ids B1/R1, V-7, V-13, A-9, P-5.

## Step 1 - Preflight

- **Stack:** `fullstack`: .NET 10 Host, Blazor WebAssembly client, xunit.v3 4.0.0, Testcontainers SQL Server 2025,
  Playwright for .NET 1.62.0. `tests/TESTING-CONVENTIONS.md` is the authority.
- **Story:** `ready-for-dev`, AC1-AC14, Q1-Q12, none [LEE]. Every scaffold follows each question's recommended option (a).
- **No progress file existed** for this story, so this run is Create.
- **TEA flags:** `tea_use_playwright_utils: false`, `tea_use_pactjs_utils: false`, `tea_pact_mcp: none`,
  `tea_browser_automation: auto`. No `project-context.md`. The knowledge fragments are TypeScript-oriented; the conventions
  file and the 7.2 scaffolds were the working references.
- **Harness reused, no new fixture, engine, project or package:**
  - Slices: two new partials of `ActiveSpaceEndpointTests` on its existing database (it already owns the Memberships
    machinery: `SeedAssignableSpaceAsync`, `wire.AddMembershipAsync`, removal/leave/Role change/Space deletion over the wire,
    `TakeApplicationLockAsync`, `MembershipsLockOf`, `RemoveUncommittedAsync`); `TaskDescriptionSliceWire` (`HoldTaskAsync`,
    `RowsAsync`, `NewEditor`); `TaskWire.WaitUntilBlockedOnALockAsync`; `HostProcess`, `RunningHost`. One partial of
    `EnvelopeLoadTests` (Weekly, `BoardScaleCollection`) for the locality measurement.
  - Merge: `Candidate`, `Network`; the conformance-case pattern.
  - Architecture: partial of `ClientStaticStateGateTests` (its detectors), `ProductionAssemblies`, `RepositoryLayout`.
  - Isolation: a reflection/source class that starts no database.
  - Client: partials of `DescriptionEditorTests` and `FakeYelloApi`.
- **Decision (recorded):** the story's tree names `tests/Yello.Tests.Slices/Sync/`; the scaffolds live in
  `Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync*.cs` instead, so they reuse that class's database and helpers rather
  than add a container-backed class (CLAUDE.md "Test memory budget"). Filter with `--filter-method "*<name>"` (names below).

## Step 2 - Generation mode

AI generation from the story and documentation. No recording mode: the route, frames and client service do not exist.
Every route, frame shape, close code, problem type and copy string is the story's recommendation, held as stand-ins in
`SyncWire` until `Yello.Contracts/Sync/` declares them.

## Step 3 - Test strategy

### Decisions the scaffolds are written against

| Q | Option | Where it shows |
|---|---|---|
| Q1 | (a) `GET /api/v1/spaces/{spaceId}/sync` through the pipeline | `SyncWire.Route`; every upgrade case; foreign-Space `404` |
| Q2 | (a) Session only | `No_Session_and_a_bearer_Token_are_each_refused_401` |
| Q3 | (a) named pipeline members in `Yello.Host.Sync` | `The_channel_is_held_by_named_members_and_the_subscriber_is_among_them` |
| Q4 | (a) editors counted in the lease registry, limit from `BoundRegistry` | 11th-editor case; `The_editor_bound_is_read_from_the_bound_registry_and_never_restated` |
| Q5 | (a) Memberships lock Shared + Role re-read in the store, `AuthorityLost` | the five ordering cases |
| Q6 | (a) Space deletion, sign-out and Account deletion all close now | close-reason theory (4 rows), session-end theory (2 rows) |
| Q7 | (a) `joined` carries state and version, no text | `Join_answers_a_server_allocated_identity_and_a_state_with_no_text` |
| Q8 | (a) `Sync` as a third surface, a frame catalogue | `SyncSurfaceTests` |
| Q9 | (a) client pings, server closes on silence by receive cancellation | ping/idle case (lowered `Sync__IdleLimit`) |
| Q10 | (a) `restarting` on `ApplicationStopping` | restart case |
| Q12 | (a) measured once, Weekly, not a gate | locality case |

### Scenario map

| AC | Level | Scaffold | Priority | Today |
|---|---|---|---|---|
| AC9 | Slices (race) | `A_REST_append_queued_behind_the_removal_of_its_author_is_the_boundary_404_and_writes_nothing` | P0 | red - **riskiest** |
| AC9 | Slices (race) | `A_REST_append_queued_behind_the_demotion_of_its_author_is_403_recorded_and_writes_nothing` | P0 | red |
| AC9 | Slices (race, socket) | `Admitted_then_revoked_the_change_is_kept_and_the_socket_closes_access_ended` | P0 | red |
| AC9 | Slices (race, socket) | `Revoked_then_arrives_nothing_is_written_nothing_is_answered_and_the_socket_closes_access_ended` | P0 | red |
| AC3, AC9 | Slices (socket) | `Retried_after_invalidation_the_frame_is_discarded_and_a_reconnect_is_the_boundary_404` (V-7) | P0 | red |
| AC1 | Slices | `The_upgrade_is_accepted_and_the_first_frame_welcomes_with_the_leases_Role` (2 rows) | P0 | red |
| AC1 | Slices | `An_open_socket_holds_no_transaction` | P0 | red |
| AC1, AC11 | Slices | `A_plain_GET_and_an_unsupported_subprotocol_are_each_refused_400` | P0 | red |
| AC2 | Slices | `The_upgrade_for_a_foreign_Space_is_the_boundary_404_recorded_CrossSpace` | P0 | red |
| AC2 | Slices | `No_Session_and_a_bearer_Token_are_each_refused_401` | P0 | red |
| AC2 | Slices | `An_absent_or_foreign_Origin_is_403_sync_origin_refused_before_the_Space_is_resolved` (3 rows) | P0 | red |
| AC3 | Slices | `A_Viewers_join_and_changes_are_refused_recorded_and_the_connection_stays` | P0 | red |
| AC3 | Slices | `A_bad_frame_is_refused_writes_nothing_and_keeps_the_connection` (3 rows) | P1 | red |
| AC3 | Slices | `A_binary_or_oversized_message_closes_with_protocol_error` (2 rows) | P1 | red |
| AC3 | Slices | `The_channel_logs_no_payload_text_title_or_Space_name` (I-17) | P0 | red |
| AC5 | Slices | `Join_answers_a_server_allocated_identity_and_a_state_with_no_text` | P0 | red |
| AC5 | Slices | `Changes_on_a_joined_Task_go_through_the_slice_and_without_a_join_are_refused` | P0 | red |
| AC5, AC10 | Slices | `A_join_or_changes_naming_another_Spaces_Task_is_refused_as_a_Task_that_exists_nowhere` | P0 | red |
| AC6 | Slices | `Admitted_changes_arrive_at_the_other_editors_of_the_Task_after_they_commit` | P0 | red |
| AC6 | Slices | `The_eleventh_editor_is_refused_at_the_bound_and_keeps_read_access` | P0 | red |
| AC6 | Slices | `A_Task_moved_to_another_Project_keeps_its_editing_lease` | P1 | red |
| AC6 | Slices | `A_restart_closes_restarting_loses_no_admitted_change_and_leases_do_not_survive_it` (V-13) | P1 | red |
| AC7 | Slices | `A_Membership_change_closes_the_open_socket_with_its_reason` (removal, leave, role-change, space-deletion) | P0 | red |
| AC7 | Slices | `Sign_out_and_Account_deletion_end_every_connection_of_the_Account` (2 rows) | P0 | red |
| AC11 | Slices | `A_ping_is_answered_and_a_silent_connection_is_closed_idle` | P1 | red |
| AC13 | Slices (Weekly) | `Product_created_Task_rows_fill_the_clustered_index_pages_densely` | P2 | **green-capable, Explicit** |
| AC8 | Merge | `A_change_whose_origin_is_the_empty_identity_is_refused_as_malformed` | P0 | red |
| AC8 | Merge | `A_replica_is_never_created_or_loaded_under_the_empty_identity` | P0 | red |
| AC6 | Arch | `No_production_code_references_a_backplane` | P0 | **green, active** |
| AC6 | Arch | `The_backplane_scan_reports_a_planted_reference` (oracle) | P1 | **green, active** |
| AC4 | Arch | `The_contract_declares_every_close_code_and_reason_once` | P0 | red |
| AC4 | Arch | `No_close_reason_is_a_literal_outside_the_contract` | P0 | red |
| AC3, AC11 | Arch | `The_frame_vocabulary_is_exactly_the_contracts` (frame snapshot) | P0 | red |
| AC3 | Arch | `The_frame_contracts_name_no_ASP_NET_or_merge_type` | P0 | red |
| AC7, AC14 | Arch | `The_channel_is_held_by_named_members_and_the_subscriber_is_among_them` | P0 | red |
| AC6 | Arch | `The_editor_bound_is_read_from_the_bound_registry_and_never_restated` | P0 | red |
| AC12 | Arch | 3 plants in `ClientStaticStateGateTests.Sync.cs` (interface-typed collection, mutable object, `ServiceDescriptor` singleton) | P1 | red |
| AC10 | Isolation | `SyncSurfaceTests`: third surface, harness never sends Sync as Session, frame catalogue | P0 | red |
| AC5, AC6, AC11, AC12 | Browser | `DescriptionEditorTests.Sync.cs`: 7 cases | P0/P1 | red |

**Not scaffolded (the develop phase's), with the reason:**
- `IsolationCases.Sync.cs` rows, the `Both(...)` split into `Http(...)` plus a Sync expectation, `SyncRunner`, the vacuity
  guards raised to `>= 3`, and the Revocation Sync step: each needs `IsolationSurface.Sync`, and adding that member turns every
  existing row's gap gate red at once. `SyncSurfaceTests` holds the AC10 gates that can be stated before it.
- The registry's deterministic two-joins-at-9 race (a test hook in the registry's own unit tests, AC6): no test project
  references `Yello.Host` internals today; the dev phase decides where the unit lives.
- The 100x burn-in of the three ordering cases: they carry `[Trait("BurnIn", "100x")]`, not a `Tier` trait, because
  `DeploymentShapeTests.Tiers` admits only Nightly/Weekly and requires every tiered test to be `Explicit`.
- Routing `FakeYelloApi.Sync.cs` through `page.RouteWebSocketAsync`: the controls are inert until then.
- `maxReplicas: 1` assertion (AC6): `DeploymentShapeTests` may already hold it; the dev phase checks and adds only if absent.

### Red phase

Every scaffold whose AC is not implemented is committed skipped with `Skip = "red: AC<n> - <why>"`. Two Architecture gates
pass today and stay active as standing regression gates: `No_production_code_references_a_backplane` and its plant oracle.
The AC13 locality case is `Explicit = true` (Weekly tier) and is a measurement, not a gate: it can pass today.

## Step 4 - Generated scaffolds

| File | Cases | Skipped | Active |
|---|---|---|---|
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Sync.cs` | 20 methods (30 rows) | 20 | 0 |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.SyncOrdering.cs` | 5 | 5 | 0 |
| `tests/Yello.Tests.Slices/Boards/EnvelopeLoadTests.Locality.cs` | 1 | 0 | 1 (Explicit) |
| `tests/Yello.Tests.Merge/Conformance/IdentityConformanceTests.cs` (+ `MergeCases.Identity.cs`) | 2 | 2 | 0 |
| `tests/Yello.Tests.Architecture/SyncChannelGateTests.cs` | 8 | 6 | 2 |
| `tests/Yello.Tests.Architecture/ClientStaticStateGateTests.Sync.cs` | 3 | 3 | 0 |
| `tests/Yello.Tests.Isolation/SyncSurfaceTests.cs` | 3 | 3 | 0 |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Sync.cs` | 7 | 7 | 0 |

**Supporting files:**
- `Yello.Tests.Shared/SyncWire.cs`: stand-ins (route, `yello.sync.v1`, the six close codes and reasons, the four problem
  types, `Sync__IdleLimit`), frame builders (`Join`, `Leave`, `Changes`, `Ping`), readers, `ConnectAsync` (a
  `ClientWebSocket` over loopback https with the held cookies and an explicit `Origin`), `RefusedAsync` (the upgrade as plain
  HTTP, to read a refusal's status and problem body), and `SyncSocket` (`ReceiveUntilAsync`, `DrainToCloseAsync`: "nothing was
  answered" is read by draining to the close, never by waiting). Swap to the contract when it exists and delete the stand-ins.
- `Yello.Tests.Client/FakeYelloApi.Sync.cs`: inert controls (`SyncFramesSent`, `SyncUrls`, `OpenSyncSockets`,
  `RefuseTheNextJoinAtTheBound`, `HoldChangesFrameAsync`, `ArriveFromAnotherEditor`, `CloseSync`).
- Made `partial` (no other change): `ClientStaticStateGateTests`, `DescriptionEditorTests`, `EnvelopeLoadTests`.

### Seed and schema constraints checked

- `SeedAssignableSpaceAsync` writes the Space, one Owner Membership (`UX_Membership_SpaceId_Owner`: one Owner per Space) and
  one `StatusDefinition`, so a Task created through the product satisfies the composite `(SpaceId, StatusId)` and
  `(SpaceId, ProjectId)` keys. The Owner and the other Member are Accounts the product registered, so `Membership.AccountId`
  -> `Account` holds; each Member is added once per Space (`AK_Membership_SpaceId_AccountId`).
- The foreign-Space case seeds its Space's Owner from an Account the product registered (not `SpaceSeeding.NewAccount()`,
  which is an unsaved entity), so the same key holds.
- Every `TaskDescriptionChange` row is written by the product (channel or REST), so `(SpaceId, TaskId)` -> `Task` and
  `AuthorAccountId` -> `Account` hold. No raw insert into the log anywhere in these scaffolds.
- The holders' statements are the product's shapes under the Space's key: `DELETE FROM dbo.[Membership] WHERE Id = @id`
  (`RemoveUncommittedAsync`) and the guarded Role `UPDATE` of one row (`DemoteMemberToViewerUncommittedAsync`, Member to
  Viewer, Roles stored by name), which the policy's block predicates admit.
- The locality case creates every Task through the product (no `SeedTasksAsync`), so it measures the generator, not a seed.

### Findings recorded while writing the scaffolds

- **The frame discriminator collides with the problem `type`.** AC5/AC6 write `edit-refused { taskId, type: bound-reached, … }`
  and `refused { type: insufficient-role }`, but AC3 discriminates every frame by `type`. The scaffolds read the refusal's
  problem type from a `problem` property (falling back to `reason` for `refused`). The develop phase names it, records the
  choice, and corrects the scaffolds in one place each.
- **7.2's browser cases will turn red when the editor moves to the channel.** `DescriptionEditorTests` (7.2) assert REST
  batches (`DescriptionBatches`, `HoldDescriptionBatchAsync`, `RefuseEveryChangeInTheNextBatch`, `FailTheNextBatch`). AC5 says
  the client no longer calls the REST change route, so those cases must move to the channel fake in the same change; the
  Viewer cases keep the REST read.
- **The `Guid.Empty` origin case finds the identity by value.** The port states no byte layout, so the conformance case
  locates the author's 16 bytes in a change inserted at the start of an empty text (the only identity it carries) and fails
  loudly, rather than passing, if a candidate does not write it verbatim.

### Existing gates the implementation will turn red (amend them deliberately, in the same change)

- **Isolation route coverage** (`IsolationCaseListTests` route gap gate) the moment `/api/v1/spaces/{spaceId}/sync` is
  mapped, until the Sync rows are live; GATE-003 fails at review if any is pending.
- **Vacuity guards** `surfaces.Length >= 2` (`IsolationCaseListTests.cs:42`, `RevocationCaseTests.cs:48`) and every
  `Both(...)` row once `IsolationSurface.Sync` exists.
- **`SpaceResolutionSeamTests.Only_the_pipeline_depends_on_the_Space_resolver`** and
  **`RefusalBoundaryGateTests.Nothing_but_the_pipeline_reads_the_Role_off_the_active_Space_context`**: admit the dispatcher
  (and registry) by name; the `BoundRegistry` reader gates admit the registry as the third named reader.
- **`Every_spaceId_endpoint_declares_exactly_one_capability`** and the role-matrix theory: the upgrade declares
  `ReadProjectsAndTasks`.
- **`ProblemTypes` uniqueness gates and `LocalisationGateTests`**: four new problem types; the bound copy in every locale.
- **Snapshot contract tests** beside the REST snapshots: the frame shapes and close codes.
- **`ClientStaticStateGateTests`** live gates once the detectors are tightened: the sync connection must pass them.
- Must stay green unchanged: `No_production_code_runs_on_a_timer_or_as_a_hosted_service`, `No_client_file_polls_on_an_interval`,
  `MergePortGateTests`, `ProbeGateTests`.

## Step 5 - Validation

- Prerequisites: clear ACs, framework configured, environment available.
- Every scaffold compiles; every red scaffold is skipped with its AC; no placeholder assertion.
- The five red unit-level cases were activated once (Merge 2, Architecture static-state plants 3) and fail for the stated
  reasons (`Admitted` not `Malformed`; no `ArgumentException` thrown; each detector's collection empty or unmatched), then
  restored from saved content in a `finally` and rebuilt.
- No CLI browser session was opened.

### Activation order (riskiest assumption first)

1. **The lock seam on the REST route** (no socket needed):
   `A_REST_append_queued_behind_the_removal_of_its_author_is_the_boundary_404_and_writes_nothing`, then the demotion case.
   If the append does not take the Memberships lock Shared before the Task row (lock order Memberships -> Task row), the
   story's definition of done (B1/R1) fails and nothing else matters.
2. **Merge identity** (T1): the two `IdentityConformanceTests` cases.
3. **The upgrade through the pipeline**: welcome, no transaction held, the `400`s, foreign Space `404`, `401`s, Origin `403`.
4. **The per-frame check**: Viewer refusals, bad frames, protocol-error, the log case.
5. **Editing**: join, changes through the slice, foreign Task, broadcast, the 11th editor, the moved Task.
6. **The two socket orderings and the retry** (AC9), then the 100x local burn-in of the three; record the result.
7. **Push**: the Membership-change theory, sign-out and Account deletion, ping/idle, restart.
8. **Gates**: `SyncChannelGateTests` red cases, static-state plants (then tighten the detectors), `SyncSurfaceTests`, the
   isolation rows and the Revocation Sync step (live before review, GATE-003).
9. **Client**: route the fake, then the 7 browser cases, moving 7.2's REST-batch cases onto the channel.
10. Locality (Explicit, Weekly): run once and record the figure.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and the correction recorded in the Debug Log, not deleted.

## Results of this run

- **Build:** `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- **Architecture, whole suite:** 613 total, 604 passed, 9 skipped, 0 failed. `SyncChannelGateTests`: 8 discovered, 2 passed,
  6 skipped. `ClientStaticStateGateTests`: 7 discovered, 4 passed (existing), 3 skipped (new).
- **Merge,** `IdentityConformanceTests`: 2 discovered, 2 skipped, 0 failed.
- **Slices,** `--filter-method` on the 26 new methods: 26 discovered, 26 skipped (25 red + the Explicit locality case),
  0 failed; no engine started.
- **Isolation,** `SyncSurfaceTests` + `IsolationCaseListTests`: 19 discovered, 16 passed (existing gates), 3 skipped (new),
  0 failed.
- **Client,** `--filter-method` on the 7 new cases: 7 discovered, 7 skipped, 0 failed.
- No full run (ATDD policy).

**Next workflow:** `bmad-dev-story`.
