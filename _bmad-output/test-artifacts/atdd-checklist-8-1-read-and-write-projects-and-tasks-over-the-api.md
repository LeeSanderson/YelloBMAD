---
stepsCompleted: ['step-01-preflight-and-context', 'step-02-generation-mode', 'step-03-test-strategy', 'step-04-generate-tests', 'step-04c-aggregate', 'step-05-validate-and-complete']
lastStep: 'step-05-validate-and-complete'
lastSaved: '2026-12-13'
storyId: '8.1'
storyKey: '8-1-read-and-write-projects-and-tasks-over-the-api'
storyFile: '_bmad-output/implementation-artifacts/8-1-read-and-write-projects-and-tasks-over-the-api.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-8-1-read-and-write-projects-and-tasks-over-the-api.md'
generatedTestFiles:
  - tests/Yello.Tests.Isolation/SurfaceParityTests.cs
  - tests/Yello.Tests.Isolation/IsolationCaseListTests.Parity.cs
  - tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ApiParity.cs
  - tests/Yello.Tests.Architecture/SurfaceBranchGateTests.cs
inputDocuments:
  - _bmad-output/implementation-artifacts/8-1-read-and-write-projects-and-tasks-over-the-api.md
  - tests/TESTING-CONVENTIONS.md
  - _bmad-output/test-artifacts/test-design-qa.md (C-5 :359, C-6 :317, surfaces as a parameter :559-568)
  - _bmad-output/test-artifacts/test-design-architecture.md (R17/T6 :231, :313)
  - _bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md (AD-4, AD-6, AD-15, AD-20, AD-24)
  - _bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md (FR-16, FR-35, NFR-5)
  - _bmad-output/planning-artifacts/epics.md (:394, :2751-2794)
  - _bmad/tea/config.yaml
---

# ATDD checklist - Story 8.1: Read and write Projects and Tasks over the API

## Summary

- **Stack:** backend (.NET 10, xunit.v3 on Microsoft.Testing.Platform). No E2E: FR-35 has no UX surface, so the E2E
  worker produced nothing. Generation mode: AI generation from the story and the code. No recording.
- **Execution mode:** sequential, by the ATDD agent itself (the step-4 workers need the whole harness context).
- **Levels follow `tests/TESTING-CONVENTIONS.md`:** ARCH and UNIT in Isolation (no database) and Architecture, INT in
  Isolation (the sweep, on `IsolationWorldFixture`) and Slices (partials of `TaskEndpointTests` on
  `MigratedDatabaseFixture`/`HostPool`). No new project, package, fixture type, engine or serial collection.
- **Dominant finding:** most of what AC2-AC4, AC6 and AC8 ask for is test-only, and the data gates are **green today**:
  the two HTTP cells of every active isolation row already agree under four named rules; the Host's Session-only Space
  endpoints are exactly the four declared narrowings; every Token-admitting endpoint is under `/api/v1/spaces/{spaceId}`
  with no Account-scoped marker; and no Host or Infrastructure type outside a short named list reads the scheme, the
  `Authorization` header or the Session cookie. The red work is the product defects (AC5 position refusal, AC7 `500`)
  and the container-backed sweep, which has never run.

## Scaffolds

| File | Cases | ACs | State today |
|---|---|---|---|
| `tests/Yello.Tests.Isolation/SurfaceParityTests.cs` | 3 methods, 9 cases once active (sweep theory x4 Roles, problem-type theory x4 Roles, enumeration fact) | AC1, AC2, AC6, AC7 | **skipped** (3 reported) |
| `tests/Yello.Tests.Isolation/IsolationCaseListTests.Parity.cs` | 5 methods, 11 cases (gap report 1, its oracle 7, narrowing gate 1, only-the-move 1, Token admission 1) | AC3, AC4, AC6 | **green - standing regression gates** |
| `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.ApiParity.cs` | 3 methods, 10 cases (read order 1, position refusal theory 8, unhandled `500` 1) | AC5, AC7 | read order **green - standing regression gate**; the other two **skipped** |
| `tests/Yello.Tests.Architecture/SurfaceBranchGateTests.cs` | 2 (the gate, its planted oracle) | AC8 | **green - standing regression gates** |

Skip reasons name their AC (`red: AC<n> - <why>`). Every skipped scaffold compiles and asserts the expected behaviour.

### Supporting test code (not cases)

| File | What | Who reads it |
|---|---|---|
| `tests/Yello.Tests.Shared/ApiNarrowings.cs` (new) | The one declared narrowing list (T1): `POST …/tasks/{taskId}/move`, `POST …/api-tokens`, `GET` and `CONNECT …/sync`, each with a reason and `TouchesProjectsOrTasks` | narrowing gate, gap report, sweep |
| `tests/Yello.Tests.Isolation/HostRouteTable.cs` | `ReadEndpointsAsync()` and `HostEndpoint` (method, pattern, declared capability, Session-only, Account-scoped, Space-scoped). `ReadAsync()` now projects from it; its callers are unchanged | narrowing gate, admission gate, sweep |
| `tests/Yello.Tests.Isolation/IsolationCases.Parity.cs` (new) | `ParityWorldAsync`: a fresh Space with an Owner and an Admin, Member and Viewer joined through Invitations, each with a Token bound there. Reuses the harness's one `JoinedThroughTheProductAsync` | sweep, problem-type theory |
| `tests/Yello.Tests.Shared/WireDatabase.cs` | `RefusalsAsync(account, space)`: kind and capability of each `AccessRefusal` row | sweep |
| `tests/Yello.Tests.Architecture/PlantedSurfaceReader.cs` (new) | The AC8 gate's plant: one method per shape (header property, header by name, cookie, authentication type, re-authentication, scheme literal) and a negative control | AC8 oracle |
| `tests/Yello.Tests.Isolation/IsolationCaseListTests.cs` | made `partial` (no other change) | - |

### Schema and constraint checks

- The sweep's world writes no row by hand. Every Membership arrives by Invitation accept, so
  `FK_Membership_Account_AccountId`, `AK_Membership_SpaceId_AccountId` and `UX_Membership_SpaceId_Owner` are the product's
  to keep. Allowed cells target random ids (the in-Space not-found) or send `{}`, so no row is written.
- The Slices cases seed through the product (`RegisterAsync`, `CreateProjectAsync`, `TwoProjectsAsync`,
  `ProjectWithTaskAsync`). The forced failure reuses `PlantFailingTaskUpdateTriggerAsync` (an `AFTER UPDATE` trigger on
  `dbo.Task`, dropped in a `finally` by `StatusRemovalWire.DropTriggerAsync`).
- `RefusalsAsync` reads `dbo.AccessRefusal.Kind` and `.Capability`, both `nvarchar` via `HasConversion<string>()`
  (`AccessRefusalConfiguration.cs:46-55`). The table has no RLS policy, so no session key is needed.

## Acceptance criteria coverage

| AC | Covered by | Notes |
|---|---|---|
| AC1 | Sweep (per Role, every Project and Task route on both surfaces); cites `ActiveSpaceEndpointTests.A_Token_acts_with_the_current_Role_read_on_each_request` and the Token rows of `RevocationCases` for "current" | No duplicate of the current-Role cases |
| AC2 | `SurfaceParityTests.Every_Space_scoped_route_answers_the_Role_identically_on_both_surfaces_as_the_matrix_decides` | Expected cell from `RoleCapabilityMatrix.Decide` (Qualified counts as admitted, as `QualifiedAuthority.Permits` does); refusal rows compared on kind and capability; narrowing cells compared to the no-credential bytes; cited-mutation list with citations; three vacuity guards |
| AC3 | `IsolationCaseListTests.Every_active_row_states_the_same_answer_on_both_HTTP_surfaces_unless_a_named_rule_says_why_not` + 7-case oracle | Rules: `token-bound-elsewhere`, `narrowing`, `outside-the-Space-API`, `the-Token-itself`. Each rule must exempt at least one live row |
| AC4 | `The_Session_only_Space_scoped_endpoints_are_exactly_the_declared_narrowings`, `Of_the_narrowings_only_the_move_touches_a_Project_or_a_Task` | Read from the Host's endpoint data source, so `MapSync`'s `GET` and `CONNECT` are seen |
| AC5 | `TaskEndpointTests.A_Token_reads_each_position_and_each_column_in_the_order_the_Session_reads` (green); `A_position_member_in_a_Task_body_is_refused_and_moves_nothing` (red, 8 cases) | Move-route Token cells already cited: the `ISO-*-MOVE` rows |
| AC6 | `Every_endpoint_that_admits_a_Token_is_under_its_Space_and_carries_no_Account_scoped_marker` (green); `SurfaceParityTests.No_list_answered_to_a_Token_carries_an_identity_of_the_same_Accounts_other_Space` (red) | Closes ledger `:419` with the gate as its guard |
| AC7 | `SurfaceParityTests.Every_non_2xx_answer_to_a_Token_carries_a_catalogued_problem_type` (red); `TaskEndpointTests.An_unhandled_failure_answers_both_surfaces_a_content_free_problem_and_is_still_logged` (red) | Catalogue read by reflection over `ProblemTypes` |
| AC8 | `SurfaceBranchGateTests` (green, with planted oracle) | Principal-readers gate (`RefusalBoundaryGateTests.cs:534-548`) and `No_Application_type_references_claims_HTTP_or_the_Host` stay as they are |
| AC9 | Not a test. Dev phase: spine note, `TESTING-CONVENTIONS.md` "API parity", ledger | - |

## Open-question dependencies (each scaffold built to the recommended option)

| Q | Option | Scaffolds that depend on it |
|---|---|---|
| Q1 | (a) narrowing scoped to Projects and Tasks | `ApiNarrowings`, both AC4 gates, the gap report's `narrowing` rule, the sweep's narrowing cells |
| Q2 | (a) refuse `positionKey`/`afterTaskId` in any case with `400 invalid-task-edit` | the position refusal theory |
| Q3 | (a) server placement is not a write | the read-order case changes a Status through the edit and expects the read to agree, not a refusal |
| Q4 | (a) no single-Project read | none (the sweep reads whatever the Host maps) |
| Q5 | (a) in-Space addresses stay | the enumeration case asserts no identity of the *other* Space and never asserts absence of the Token's own Space's addresses |
| Q6 | (a) no OpenAPI | none |
| Q7 | (a) built-in exception handler, new type, fixed detail | the unhandled-`500` case (type literal, one detail on both surfaces, log still records) |
| Q8 | (a) Token read and write classes in the Weekly `EnvelopeLoadTests` | **no scaffold**: it is a change to an existing `Tier=Weekly` class, left to the dev phase |
| Q9 | (a) gap report in `IsolationCaseListTests`, sweep in a new Isolation class on `IsolationWorldFixture` | file placement of all Isolation scaffolds |
| Q10 | (a) status, type and body bytes; `traceId` removed by a named rule; no headers | the sweep's `Agreement` and `Comparable` |

## Placeholders and stand-ins the dev phase replaces

1. `TaskEndpointTests.ApiParity.cs`: `UnexpectedFailureType = "urn:yello:problem:unexpected-failure"` stands in for
   `ProblemTypes.UnexpectedFailure`. Replace the literal with the property when Q7's type is added.
2. `SurfaceParityTests.CitedMutations`: two entries (`DELETE …/spaces/{spaceId}` citing `ISO-DELETE-SPACE-OWN`, `DELETE
   …/membership` citing `ISO-LEAVE-VIEWER`). Derived by reading the route list, never run. If the first run shows another
   route acting on `{}` or random ids (for example an ownership offer or Invitation issue that accepts an empty body),
   add it here with its citation. Do not let the sweep reach it.
3. `SurfaceParityTests.BodyFor`: `{}` for every `POST`/`PATCH`/`PUT`. Assumed to give the route's own `400` or the
   in-Space `404`, never a write.
4. `SurfaceParityTests` enumeration case: `OwnerOfTwoAsync` seeds no Invitation or ownership offer in either Space, so the
   Invitation and offer lists are empty in A and their absence check is weak. Seed one pending Invitation and one offer in
   **B** (and one in A as the anchor) before activating, or cite I-13 if `CaseRun`'s disclosure check already covers it.
5. `TaskEndpointTests.ApiParity.cs`: `PositionMembers` (`positionKey`, `PositionKey`, `POSITIONKEY`, `afterTaskId`,
   `AfterTaskID`) and the values sent (`"a0"`, or a real Task id of the same Project for `afterTaskId`).
6. The position refusal expects `invalid-task-edit` on **Task create** too, as the story says. Create's existing title
   refusal is `invalid-task-title`. If the dev phase picks a different type for create, change the one assertion and
   record it.
7. The unhandled-`500` case looks for `"   at "` and `"Exception"` as stack signs and uses the title "Kestrel quarterly
   secret" as content that must not leak.
8. `HostEndpoint` matches the Host's internal `SessionOnlyEndpoint` and `AccountScopedEndpoint` by full type name,
   because Isolation has no friend access to `Yello.Host`. A rename of either type turns the narrowing gate's vacuity
   guard red, not silent.
9. `SurfaceBranchGateTests.AllowedReaders`: decided from the first run, narrower than the story's sketch. The
   establishment, the anti-forgery filter, sign-in and the sync upgrade read the *principal* only, so they are not
   listed. `AcsEmailSender` is listed because it writes an `Authorization` header on its own outbound request to ACS.
   The list fails if an entry stops reading (no stale exemptions).

## Red-phase verification (2026-12-13)

- `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- Isolation, filtered to `IsolationCaseListTests` and `SurfaceParityTests`: 31 discovered, 28 passed, 3 skipped, 0 failed.
  The 3 skipped are the `SurfaceParityTests` methods (a skipped theory reports once). The 11 new list-test cases pass,
  next to the 17 existing ones. No SQL Server started.
- Slices, filtered by method to the three new methods: 3 discovered, 1 passed (read order), 2 skipped, 0 failed. This run
  started the suite's one engine, for the one active case.
- Architecture, whole: 652 total, 652 passed, 0 skipped (650 before plus the 2 new).
- Plants: the AC8 oracle is a permanent test (`The_scan_catches_a_planted_read_of_each_shape`) and passes. The AC3
  oracle is a permanent theory (7 synthetic rows) and passes. No plant was made in production code.

## Estimated added run time

- Isolation: `IsolationCaseListTests` gains two in-process route-table reads (about 2-3 s each). When active, the sweep
  builds one four-Role world per Role row (about 3-4 s each) and sends about 53 routes x 2 surfaces, with 3 refusal reads
  per cell and about half the cells on the 50 ms not-found floor: about 6-8 s per row, **about 30-45 s** for the four
  rows. The problem-type theory adds about 20-25 s and the enumeration case about 5 s. **Total about 1-1.5 min**, under
  the 3-minute bound. If it grows past that, fold the problem-type gate into the sweep's cells (it already has both
  answers) and build the parity world once per class with a lazily started shared task.
- Slices: the position theory is 8 cases on the pooled Host (about 1 s each); the `500` case starts one Host process
  for its log (about 4 s). About 15 s.
- Architecture: under 1 s.

## Activation order (riskiest assumption first)

1. `SurfaceParityTests.Every_Space_scoped_route_answers_the_Role_identically_on_both_surfaces_as_the_matrix_decides`:
   the non-destructive-target and cited-mutation assumptions. If wrong, the sweep destroys its own world or reports false
   gaps. Run it alone first and read every failure line.
2. `SurfaceParityTests.Every_non_2xx_answer_to_a_Token_carries_a_catalogued_problem_type`.
3. `TaskEndpointTests.A_position_member_in_a_Task_body_is_refused_and_moves_nothing`: red until the body readers refuse
   (Q2). Grep the client first: it must never send those members.
4. `TaskEndpointTests.An_unhandled_failure_answers_both_surfaces_a_content_free_problem_and_is_still_logged`: red until
   the exception handler and the type exist (Q7). Then tighten the existing `>= 500` assertions where it is one line
   (`TaskEndpointTests.ProjectMove.cs:677`, `TaskEndpointTests.StatusBulkMove.cs:855`, `ProjectEndpointTests.SpaceDefaults.cs:951`,
   `.SpaceDefaultRemovalRace.cs:387`, `.StatusRemovalRace.cs:301`, `ActiveSpaceEndpointTests.AssignTask.cs:672`,
   `.DeleteSpace.cs:309`, `.IssueInvitationOutbox.cs:135`, `.OfferOwnershipOutbox.cs:209`; `ProbeTests.cs:90` answers a dead
   database and may be a `503`, so check it before tightening).
5. `SurfaceParityTests.No_list_answered_to_a_Token_carries_an_identity_of_the_same_Accounts_other_Space`, after
   placeholder 4.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and
the correction recorded in the Debug Log, not deleted.

## Validation against the workflow checklist

- Prerequisites: story `ready-for-dev` with testable ACs; framework present (xunit.v3, existing fixtures). Playwright
  config items do not apply (backend scaffolds).
- Every red scaffold is skipped with a reason naming its AC; none uses a placeholder assertion.
- Story metadata and handoff paths are in the frontmatter. No CLI browser sessions were opened. No temp artifacts were
  left outside the scratchpad.
- Next workflow: `bmad-dev-story`.
