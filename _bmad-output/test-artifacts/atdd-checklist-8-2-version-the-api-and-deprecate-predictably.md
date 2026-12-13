---
stepsCompleted: ['step-01-preflight-and-context', 'step-02-generation-mode', 'step-03-test-strategy', 'step-04-generate-tests', 'step-04c-aggregate', 'step-05-validate-and-complete']
lastStep: 'step-05-validate-and-complete'
lastSaved: '2026-12-13'
storyId: '8.2'
storyKey: '8-2-version-the-api-and-deprecate-predictably'
storyFile: '_bmad-output/implementation-artifacts/8-2-version-the-api-and-deprecate-predictably.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-8-2-version-the-api-and-deprecate-predictably.md'
generatedTestFiles:
  - tests/Yello.Tests.Architecture/ContractCompatibilityTests.cs
  - tests/Yello.Tests.Architecture/ContractSnapshotTests.cs
  - tests/Yello.Tests.Architecture/ApiVersionGateTests.cs
  - tests/Yello.Tests.Architecture/ApiVersionWireTests.cs
  - tests/Yello.Tests.Architecture/OperationsRecordTests.Versions.cs
  - tests/Yello.Tests.Isolation/IsolationCaseListTests.Versioning.cs
  - tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.Versioning.cs
  - tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CacheControl.cs
  - tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.PositionBaseline.cs
inputDocuments:
  - _bmad-output/implementation-artifacts/8-2-version-the-api-and-deprecate-predictably.md
  - tests/TESTING-CONVENTIONS.md
  - _bmad-output/test-artifacts/test-design-qa.md (C-1 :315, C-2 :316, C-3 :376, C-4 :377, release gate :246, :531)
  - _bmad-output/test-artifacts/test-design-architecture.md (:549-550)
  - _bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md (AD-19 :231-236, :336, :341)
  - _bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md (FR-37, assumption 8 :899)
  - _bmad-output/planning-artifacts/epics.md (:203, :395, :2796-2830)
  - _bmad-output/implementation-artifacts/deferred-work.md (:419, :1431, :1438, :1446)
  - _bmad/tea/config.yaml
---

# ATDD checklist - Story 8.2: Version the API and deprecate predictably

## Summary

- **Stack:** backend (.NET 10, xunit.v3 on Microsoft.Testing.Platform). The E2E worker produced nothing: FR-37 has no
  UX surface. Generation mode: AI generation from the story and the code, with no recording.
- **Execution mode:** sequential, by the ATDD agent itself. The step-4 workers would need the whole harness context.
- **Levels follow `tests/TESTING-CONVENTIONS.md` and the story's Q8 (a):**
  - UNIT and ARCH in `Yello.Tests.Architecture`: the compatibility rule, the catalogue rules, the literal gate, the
    snapshot facts, and the in-process wire cases on a loopback Kestrel.
  - ARCH in `Yello.Tests.Isolation`: the route-shape, version-set and snapshot-route gates, on `HostRouteTable` with no
    database.
  - INT in `Yello.Tests.Slices`: partials of existing classes on `MigratedDatabaseFixture`/`HostPool`.
  - No new project, package, fixture type, engine, serial collection or container-backed class.
- **Dominant finding:** the wire is already versioned the way AD-19 wants, but nothing declares or locks it.
  - An unserved version (`v2`, `v0`, `x`) already answers the boundary `404 not-available` byte for byte and records no
    refusal.
  - The Host's and the client's code carries no version literal; every `/api/v1` there is in a comment.
  - The Token-admission copy agrees with the Host's own predicate on every endpoint.
  - The red work is the catalogue, the snapshot and its rule, the deprecation middleware and record, and Q9.

## Scaffolds

| File | Methods (cases once active) | ACs | State today |
|---|---|---|---|
| `tests/Yello.Tests.Architecture/ContractCompatibilityTests.cs` | 5 (35: 19 breaking pairs, 13 growth pairs, a removal beside a different-typed addition, 2 re-baseline) | AC5 | **skipped** (5 reported) |
| `tests/Yello.Tests.Architecture/ContractSnapshotTests.cs` | 6 | AC4, AC5, AC6 | **1 green - standing gate** (the schema exporter probe); 5 **skipped** |
| `tests/Yello.Tests.Architecture/ApiVersionGateTests.cs` | 8 (15: broken-catalogue theory 6, well-formed theory 4) | AC1, AC3, AC6, AC7 | **3 green - standing gates** (literal-scan oracle, every route under `/api/v1/`, subprotocol `yello.sync.v1`); 5 **skipped** |
| `tests/Yello.Tests.Architecture/ApiVersionWireTests.cs` | 3 | AC3, AC7 | **skipped** (3) |
| `tests/Yello.Tests.Architecture/OperationsRecordTests.Versions.cs` (partial) | 1 | AC7 | **skipped** |
| `tests/Yello.Tests.Isolation/IsolationCaseListTests.Versioning.cs` (partial) | 8 (24: route-shape oracle 12, version-set oracle 6, 2 Token-admission, 4 gates) | AC2, AC3, AC4, AC5, AC8 | **20 cases green - standing gates** (both oracles, the admission agreement and its plant); 4 **skipped** |
| `tests/Yello.Tests.Slices/Projects/ProjectEndpointTests.Versioning.cs` (partial) | 2 (4: unserved theory 3, upper case 1) | AC2 | **green - standing gates** |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.CacheControl.cs` (one method added) | 1 | AC7 | **green - standing gate** |
| `tests/Yello.Tests.Slices/Tasks/TaskEndpointTests.PositionBaseline.cs` (partial) | 1 (4: two bodies x two surfaces) | AC8 (Q9) | **skipped** |

Each skip reason names its AC (`red: AC<n> - <why>`). Every skipped scaffold compiles and asserts the expected behaviour.

### Supporting test code (not cases)

| File | What |
|---|---|
| `tests/Yello.Tests.Architecture/ContractSnapshot.cs` (new) | The snapshot model (`ContractSnapshot`, `SnapshotRoute`, `SnapshotMember`, `SnapshotShape`, `SnapshotInput`, `SnapshotVocabulary`, `SnapshotLimit`), `BreakKind`, `ContractBreak`. Also the stand-ins `ContractCompatibility.Breaks` and `ContractSnapshots.Generate/Read/Serialise/Rebaseline/FileOf/RebaselineCommand` |
| `tests/Yello.Tests.Architecture/ApiVersionStandIns.cs` (new) | Stand-ins for the product's catalogue (`Catalogue`, `CatalogueTypeName`, `MinimumNoticeDays` 90), its startup check (`ProblemsIn(catalogue, published)`) and its middleware (`UseDeprecationHeaders(app, catalogue)`). Also the synthetic `VersionDeclaration` and `VersionState` |
| `tests/Yello.Tests.Architecture/PlantedVersionLiteral.cs` (new) | The literal gate's plant: a route constant, a subprotocol, an upper-case route, a concatenated stem and an interpolated path. Two negative controls: `/api/{**path}` and `/api` |
| `tests/Yello.Tests.Isolation/HostRouteTable.cs` | `ReadRouteEndpointsAsync()` returns each `HostEndpoint` with its framework `RouteEndpoint`. `ReadEndpointsAsync()` now projects from it, and its callers are unchanged |

### Schema and constraint checks

- **The Slices cases seed only through the product.** `RegisterAsync` makes the Account, Personal Space and Owner
  Membership. `CreateAsync`, `ProjectWithTaskAsync` and `IssueTokenAsync` make the Project, Task and Token.
  - `UX_Account_NormalizedEmailAddress` holds because every address is random.
  - The product keeps `FK_Membership_Account_AccountId`, `FK_Task_Project` and the composite `(SpaceId, TaskId)` key
    of `TaskDescriptionChange`.
  - No row is written by hand.
- **The unserved-version case reads `dbo.AccessRefusal`** through `RefusalKindsAsync`, by `AccountId` and
  `TargetSpaceId`. That table has no RLS policy. The boundary anchor names a random Space id, so no foreign key is
  involved.
- **The Q9 description body is a real change** made by a replica of the real strategy (`NewEditor`, `BatchOf`). The
  assignee body unassigns (`membershipId: null`), so it needs no Membership id.
- **Architecture and Isolation scaffolds need no database.**

## Acceptance criteria coverage

| AC | Covered by | Notes |
|---|---|---|
| AC1 | `ApiVersionGateTests.No_production_assembly_but_the_catalogue_carries_a_version_literal` (red) and its oracle (green); `The_catalogue_declares_v1_alone_current_with_its_prefix_and_subprotocol` (red); `Every_contract_route_answers_under_the_v1_prefix` (green, T1 guard) | Literals are read from IL (`ldstr` and string constants), as `No_close_reason_is_a_literal_outside_the_contract` reads them. Matching is case-insensitive and catches the bare stem `/api/v` |
| AC2 | `IsolationCaseListTests.Every_API_endpoint_starts_with_a_served_version_...` (red) and its 12-row oracle (green); `ProjectEndpointTests.An_unserved_version_answers_the_boundary_404_byte_for_byte_and_records_nothing` (green, 3 cases); `An_upper_case_version_segment_is_routed_as_the_lower_case_version` (green) | The fallback and the probes are exempt by rule. Routing is case-insensitive, so `/api/V1` is `v1` (recorded) |
| AC3 | `IsolationCaseListTests.The_routed_versions_are_exactly_the_served_versions_and_at_most_two` (red) and its 6-row oracle (green); `ApiVersionGateTests.A_catalogue_that_breaks_a_version_rule_is_refused` (`three-served`); `ApiVersionWireTests.A_v1_route_answers_the_same_bytes_with_a_second_version_mapped_beside_it` (red) | The synthetic `v2` exists in test code only |
| AC4 | `ContractSnapshotTests` (compatible, vacuity, sorted and LF, readers' members) (red); `IsolationCaseListTests.Every_route_a_served_versions_snapshot_holds_is_still_mapped_on_the_same_surface` (red); the schema exporter probe (green) | Route part in Isolation (Q8 (a)); types, vocabularies, limits and frames in Architecture |
| AC5 | `ContractCompatibilityTests` (35 cases, red); `Every_served_versions_committed_snapshot_is_current` and `Every_route_the_Host_maps_under_a_served_version_is_in_its_snapshot` (red) | Four kinds, each its own assertion. Running plants 1-5 against the real files stays a dev-phase Debug Log task |
| AC6 | `ApiVersionGateTests.The_served_subprotocols_are_exactly_the_served_versions_subprotocols` (red); `The_sync_subprotocol_is_numbered_as_the_API_path_version` (green); frame growth rows in `ContractCompatibilityTests`; 16-frame vacuity guard | `SyncChannelGateTests` is untouched: the dev phase folds or cites it under Q5 |
| AC7 | `ApiVersionGateTests` broken and well-formed catalogue theories (red); `ApiVersionWireTests` deprecated and current cases (red); `OperationsRecordTests.The_record_lists_exactly_the_catalogues_versions_and_the_deprecation_policy` (red); `ActiveSpaceEndpointTests.No_answer_under_the_current_version_announces_a_deprecation` (green) | The deprecated case also asks `/api/V1`, so case-insensitive routing cannot skip the headers |
| AC8 | `IsolationCaseListTests.The_Token_admission_copy_agrees_with_the_Hosts_own_predicate_on_every_endpoint` (green) and its plant (green); `TaskEndpointTests.A_position_member_in_the_assignee_or_description_body_is_refused_and_writes_nothing` (red, Q9) | Ledger `:1446`: the copy is pinned to `ApiTokenAuthentication.AdmitsTokens`, run by reflection on a `DefaultHttpContext` routed to each real endpoint. No `InternalsVisibleTo` change. `:419` needs no scaffold |
| AC9 | Not a test. Dev phase: spine note, conventions section, operations section, ledger | - |

## Open-question dependencies (each scaffold built to the recommended option)

| Q | Option | Scaffolds that depend on it |
|---|---|---|
| Q1 | (a) no Asp.Versioning; own middleware | `ApiVersionWireTests` (calls `UseDeprecationHeaders`, never `AddApiVersioning`); the unserved-version Slices theory (expects the fallback `404`, never a `400`); the literal gate |
| Q2 | (a) no product `v2` | `ApiVersionWireTests.A_v1_route_answers_the_same_bytes_...` (synthetic `v2` in test code); the version-set gate expects `{1}` |
| Q3 | (a) readers declare their accepted members | `ContractSnapshotTests.Every_document_readers_declared_members_equal_its_request_records_members`; the input part of every snapshot fact |
| Q4 | (a) growth passes, a separate "current" fact fails until recorded | `Every_served_versions_committed_snapshot_is_current`; `Every_route_the_Host_maps_under_a_served_version_is_in_its_snapshot`; `The_rebaseline_refuses_a_breaking_difference`, `The_rebaseline_writes_a_growth` |
| Q5 | (a) a new frame member or type is growth | `ContractCompatibilityTests` growth rows `frame-member-added`, `frame-type-added`. If (b) is taken because the client cannot tolerate unknown members, move those two rows to the breaking theory as `Removed` or a new kind and record it |
| Q6 | (a) 90 days; `Link` to the record | `ApiVersionStandIns.MinimumNoticeDays`; the catalogue theories; `ApiVersionWireTests` (`Link` asserted only for `rel="deprecation"`); `OperationsRecordTests` (`"90 days"`) |
| Q7 | (a) no OpenAPI | none (a ledger decision) |
| Q8 | (a) route part in Isolation | file placement of `IsolationCaseListTests.Versioning.cs` and its stand-in reader of the committed file |
| Q9 | (a) refuse position members on both bodies | `TaskEndpointTests.PositionBaseline.cs` (all 4 cases). **It must land before the `v1` baseline is generated**; otherwise the refusal narrows a published version |

## Placeholders and stand-ins the dev phase replaces

1. **`ContractSnapshot.cs`, the model.** The record shapes are a proposal. If the generator wants another shape, change
   the model and `ContractCompatibilityTests`' `Baseline()` and helpers together. Do not drop rows.
2. **`ContractCompatibility.Breaks`** throws `NotSupportedException`. Write the rule.
3. **`ContractSnapshots.Generate`, `Read`, `Serialise` and `Rebaseline`** throw `NotSupportedException`.
   - `Rebaseline` must refuse a break with an `InvalidOperationException` whose message names the kind and the member.
   - The oracle tells the refusal from the stand-in by the exception type.
4. **`ContractSnapshots.RebaselineCommand`:** `YELLO_CONTRACT_SNAPSHOT=update dotnet test ... --filter-class
   "*ContractSnapshotTests"`. A placeholder: replace it with the path the dev phase builds.
5. **`ContractSnapshots.Folder`:** `tests/Yello.Tests.Architecture/ContractSnapshots/v<n>.json`. The baseline file is
   **not generated**: it must come from the dev phase's generator after Q9 lands, never by hand.
6. **`ApiVersionStandIns`.**
   - `CatalogueTypeName = "Yello.Contracts.ApiVersions"` is the one type the literal gate exempts. Its nested types are
     exempt too.
   - `Catalogue`, `ProblemsIn(catalogue, published)` and `UseDeprecationHeaders(app, catalogue)` throw. Point them at
     the product's catalogue, startup check and middleware.
   - `published` is every version with a committed snapshot file, which is how "a served version vanished with no
     `Withdrawn` entry" is detected.
   - `VersionDeclaration` and `VersionState` stand in for the product's entry type. Map it, or replace it.
7. **`VersionDeclaration.Prefix` and `.Subprotocol`** derive `/api/v{n}` and `yello.sync.v{n}` in test code. Once the
   catalogue derives them, read the product's values. `ApiVersionWireTests` maps its probe through this prefix.
8. **`ContractSnapshotTests.ServedVersions()` and `IsolationCaseListTests.ServedVersionsStandIn()`** throw. Read the
   catalogue's served set.
9. **`ContractSnapshotTests.AcceptedMembersOf`** reads a static `AcceptedMembers` property (`IEnumerable<string>`) on
   each reader by reflection. The name and type are the dev phase's choice. `DocumentReaders` lists seven readers and
   their records:
   - `TaskCreateBody` with `CreateTaskRequest`;
   - `TaskEditBody` with `EditTaskRequest`;
   - `TaskMoveBody` with `MoveTaskRequest`;
   - `TaskProjectMoveBody` with `MoveTaskToProjectRequest`;
   - `TaskDescriptionBody` with `TaskDescriptionChangesRequest`;
   - `TaskAssigneeEndpoints` with `AssignTaskRequest`;
   - `OwnershipOfferEndpoints` with `OfferOwnershipRequest`.

   `ProjectEndpoints` and `ApiTokenEndpoints` were left out because they read no `JsonDocument`. Confirm how they read
   their bodies and add them if they are readers.
10. **`IsolationCaseListTests.CommittedRoutes`** assumes the file's route part is
    `{"routes":[{"method","pattern","surface","query"}]}`. The surface names are `token`, `session-only` and `account`.
    Align it with the generator.
11. **`ApiVersionWireTests` headers.**
    - `Deprecation` is expected as `@` plus the Unix seconds of **midnight UTC** of `AnnouncedOn`.
    - `Sunset` is expected as the RFC 1123 date of midnight UTC of `SunsetOn`.
    - If the product picks another instant (for example the end of the sunset day), change the two expectations and
      record why.
    - The probe's two anonymous response shapes are test data.
12. **`OperationsRecordTests.Versions`.**
    - The heading must contain `API versions and deprecation`.
    - Each catalogue version must sit on one line with its state's name.
    - The policy phrases are `90 days`, `Deprecation`, `Sunset`, `rel="deprecation"`, `until its sunset` and
      `not-available`.
    - Every `v<n>` in the section must be a catalogue version.
13. **`TaskEndpointTests.PositionBaseline`** expects `invalid-task-edit` on both bodies, as Q9 (a) says. The description
    route's other refusals are `invalid-description-changes`. If the dev phase picks that type for the description
    body, change the one assertion and record it. The case reuses `PositionMembers` from `TaskEndpointTests.ApiParity.cs`.
14. **Break kinds decided where the story is ambiguous.**
    - A vocabulary value removed is `Narrowed`. The story lists it under both Removed and Narrowed.
    - A query parameter removed is `Narrowed`.
    - A new **required** request member is `Narrowed`. This is implied by "a new optional request member" being growth.
    - A route moved from Token-reachable to Session-only is `Narrowed`. It is added here and not in the story's list.

## Findings for the dev phase

- **15 `*Routes` classes and 98 paths, not "about 22 classes".** `Every_contract_route_answers_under_the_v1_prefix`
  guards those counts.
- **The Host and the client carry no version literal in code.** A source grep finds only doc comments. The AC1 gate's
  red is the 15 contract route classes, `SyncRoutes` and `SyncProtocol`.
- **Routing matches `/api/V1/…` as `v1`.** A deprecation middleware keyed on a case-sensitive path prefix would skip the
  headers on that request. Match the version case-insensitively or by endpoint. `ApiVersionWireTests` asks both
  cases.
- **The schema exporter works as the story hoped**, with one trap:
  - With `JsonSerializerOptions.Web` and `TreatNullObliviousAsNonNullable = true`, it reports `title` and `projectId`
    not nullable and `dueDate` and `assigneeMembershipId` nullable. It reports `uuid` and `date-time` formats and sees
    the `init` members (`labelIds`, `assigneeMembershipId`, `projectId`).
  - The trap: `new JsonSerializerOptions(JsonSerializerDefaults.Web)` has no type-info resolver, and the exporter
    needs one. Use `JsonSerializerOptions.Web`.
- **Ledger `:1446` can close on a green gate.** The Host's internal predicate is reached by reflection, so no
  `InternalsVisibleTo` for Isolation is needed. The plant, a copy that ignores the Session-only marker, is reported on
  exactly the four narrowings.

## Activation order

The riskiest assumption is first: that a pure rule can tell the four breaking kinds apart, rename from removal and the
nullability directions, with no false break on growth.

1. **`ContractCompatibilityTests`**, all 5 methods. A pure rule with no catalogue needed. If the rule cannot be written
   to this oracle, the whole AC5 design moves.
2. **`ApiVersionGateTests`**, in this order:
   - the catalogue fact (AC1);
   - the literal gate (AC1), with the refactor of the 15 route classes and `SyncProtocol`; then Architecture whole, and
     Isolation whole once (T9);
   - the subprotocol fact (AC6);
   - the two catalogue theories (AC3, AC7).
3. **`IsolationCaseListTests.Versioning`**: the route-shape gate and the version-set gate (AC2, AC3).
4. **`TaskEndpointTests.PositionBaseline`** (Q9). It must come before the baseline exists.
5. **`ContractSnapshotTests`**:
   - the readers' declared members first (Q3);
   - then generate `v1.json` and activate compatible, current, vacuity and sorted;
   - then the two snapshot-route facts in `IsolationCaseListTests.Versioning`;
   - then run plants 1-5 into the Debug Log.
6. **`ApiVersionWireTests`** (AC3, AC7) with the middleware, then **`OperationsRecordTests.Versions`** with the record
   section.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected
and the correction recorded in the Debug Log, not deleted.

## Verification (ATDD phase)

- `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- Architecture, whole suite: 675 total, 656 passed, 19 skipped, 0 failed. All 19 skips are this story's scaffolds.
- Architecture, per new class (reported counts; a skipped theory reports once):

  | Class | Discovered | Skipped | Passed |
  |---|---|---|---|
  | `ContractCompatibilityTests` | 5 | 5 | 0 |
  | `ContractSnapshotTests` | 6 | 5 | 1 |
  | `ApiVersionGateTests` | 8 | 5 | 3 |
  | `ApiVersionWireTests` | 3 | 3 | 0 |
  | `OperationsRecordTests.Versions` (new method) | 1 | 1 | 0 |

- Isolation, `--filter-class "*IsolationCaseListTests"`: 52 total, 48 passed, 4 skipped, 0 failed. The new partial
  adds 24 reported: 20 passed (12 + 6 + 2) and 4 skipped.
- Slices, filtered to the new methods: 6 total, 5 passed, 1 skipped, 0 failed. The breakdown:
  - unserved-version theory: 3 passed;
  - upper case: 1 passed;
  - no deprecation header: 1 passed;
  - Q9 theory: 1 skipped.

  Log: `artifacts/test-runs/8-2-version-the-api-and-deprecate-predictably-atdd-slices.log`.
- No deferred-work entry was added by this phase.

## Next workflow

`bmad-dev-story` on the story file. `bmad-testarch-automate` comes after implementation.
