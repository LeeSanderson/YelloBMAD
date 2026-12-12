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
storyId: '7.5'
storyKey: '7-5-see-who-else-is-here'
storyFile: '_bmad-output/implementation-artifacts/7-5-see-who-else-is-here.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-7-5-see-who-else-is-here.md'
detectedStack: 'fullstack'
generationMode: 'ai-generation'
executionMode: 'sequential (unattended run; every suite shares one build and the Slices engine)'
generatedTestFiles:
  - 'tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Presence.cs'
  - 'tests/Yello.Tests.Slices/Sync/PresenceTimingTests.cs'
  - 'tests/Yello.Tests.Architecture/PresenceContractGateTests.cs'
  - 'tests/Yello.Tests.Architecture/DesignFoundationGateTests.Presence.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.Presence.cs'
  - 'tests/Yello.Tests.Client/FakeYelloApi.Presence.cs'
  - 'tests/Yello.Tests.Client/FakeSyncHub.cs (Presence added)'
  - 'tests/Yello.Tests.Client/FakeYelloApi.Sync.cs (present/absent accepted)'
  - 'tests/Yello.Tests.Shared/SyncWire.cs (Present, Absent, OthersIn, ReceivePresenceAsync, PresenceSilenceSetting)'
  - 'tests/Yello.Tests.Isolation/IsolationCases.Sync.cs (2 rows pending until 7.5)'
inputDocuments:
  - '_bmad-output/implementation-artifacts/7-5-see-who-else-is-here.md'
  - '_bmad-output/test-artifacts/atdd-checklist-7-4-edit-a-description-at-the-same-time-as-someone-else.md'
  - '_bmad-output/test-artifacts/test-design-qa.md'
  - 'tests/TESTING-CONVENTIONS.md'
  - '_bmad/tea/config.yaml'
---

# ATDD Checklist - Epic 7, Story 7.5: See who else is here

## Story summary

As someone editing a Task, I want to know who else is on it, so that I understand why the text is moving. Requirements:
**FR-32**, **NFR-3** (Presence clause), **UX-DR34**, **UX-DR38**, with NFR-9, NFR-8, AD-8, AD-10, AD-14, AD-25 and the test-design
ids P-8, I-16, X-7. Ledger lines carried in: `:59`, `:315`, `:842`, `:1002`, `:1023`, `:1202`.

## Step 1 - Preflight

- **Stack:** `fullstack`: .NET 10 Host, Blazor WebAssembly client, xunit.v3 4.0.0, Testcontainers SQL Server 2025, Playwright for
  .NET 1.62.0. `tests/TESTING-CONVENTIONS.md` is the authority.
- **Story:** `ready-for-dev`, AC1-AC10, Q1-Q12 (none [LEE]). Every scaffold follows each question's recommended option (a).
- **No progress file existed** for this story, so this run is Create.
- **TEA flags:** `tea_use_playwright_utils: false`, `tea_use_pactjs_utils: false`, `tea_pact_mcp: none`,
  `tea_browser_automation: auto`. No `project-context.md`. The knowledge fragments are TypeScript-oriented; the conventions file
  and the 7.3/7.4 scaffolds were the working references.
- **Harness reused:**
  - Slices: a partial of `ActiveSpaceEndpointTests` (its sync world `SyncWorldAsync`, `JoinedEditorAsync`, `RemoveOverWireAsync`,
    `MadePresentAsync`, the Session-bound helpers `SeedCrowdedSpaceAsync`, `RecordPresenceAsync`, `LivePresenceCountAsync`,
    `PresenceBound`, and `TakeApplicationLockAsync`); `TaskWire` (`RegisterAsync`, `AddMemberAsync`,
    `WaitUntilBlockedOnALockAsync`); `SyncTimingCollection`.
  - Architecture: partial of `DesignFoundationGateTests` (`CssCorpus`, `SelectsComponent`, `SelectorBranches`,
    `LastCompoundClasses`, `IsTranslucent`, `TranslucentColourCarriers`, `AssertNoProblems`, `TombstoneAvatarClass`).
  - Client: partial of `DescriptionEditorTests` (`OwnerSpace`, `Seed`, `TwoPagesOnOneTask`, `OpenPanelAsync`), `FakeSyncHub`,
    `FakeYelloApi`, `KeyboardHarness.RecordAnnouncements` / `WaitUntilSaidAsync` / `SaidAsync`, `page.Clock` as `RoleDropTests`.
  - Isolation: the row pattern of `IsolationCases.TaskDescription.cs`, `PendingUntil`.
- **Decision (recorded): one new container-backed class.** `tests/Yello.Tests.Slices/Sync/PresenceTimingTests` in the existing
  `SyncTimingCollection` (`DisableParallelization`). The story puts P-8 in a timing collection; `ActiveSpaceEndpointTests` is in
  none and its partials cannot join one; folding it into `DescriptionConvergenceTimingTests` would hang FR-31/NFR-4 class traits
  on Presence cases. It is one more database on the Slices suite's one engine, not another engine. Everything else reuses
  existing classes (no new Client class, so no new browser fixture).

## Step 2 - Generation mode

AI generation from the story and documentation. No recording mode: the frames, the registry, the client store and the indicator
do not exist. Every new contract member is reached through a stand-in until it exists:

| Stand-in | Where | Replace with |
|---|---|---|
| `"present"`, `"absent"`, `"presence"` literals | `SyncWire.Present/Absent/IsPresenceFor`, `FakeSyncHub`, `FakeYelloApi.Sync.cs`, `FakeYelloApi.Presence.cs`, `DescriptionEditorTests.Presence.cs` | `SyncFrameTypes.Present/Absent/Presence` and the frame records |
| reflection on `SyncFrameTypes.Present/Absent/Presence`, `PresentFrame`, `AbsentFrame`, `PresenceFrame` | `PresenceContractGateTests.cs` | direct references |
| `Sync__PresenceSilence` | `SyncWire.PresenceSilenceSetting` | `SyncOptions.PresenceSilence`'s binding (keep the name or correct it here) |
| `Yello/SpacePresence/{spaceId}` | `ActiveSpaceEndpointTests.SpacePresenceLockOf` | the `ApplicationLocks` member the dev phase adds |
| Copy "{n} here", "{n} people here", "Only you here" | `DescriptionEditorTests.Presence.cs` `CountCopy`, `AnnouncedCopy` | the `ClientCopy.resx` wording (Q5 a) |
| `.presence-indicator`, `__dot`, `__count`, `presence-arrive` | Architecture and Client scaffolds | the names Q11 (a) recommends; correct together if they change |

## Step 3 - Test strategy

| AC | Level | Scaffold | Priority | Today |
|---|---|---|---|---|
| AC2 (P-8, NFR-3) | Slices, `SyncTimingCollection` | `PresenceTimingTests.Presence_disappears_from_another_socket_within_ten_seconds` (absent, close, silent) | P1 | red (3) - **riskiest, activate first** |
| AC2 (P-8) | Slices, `SyncTimingCollection` | `PresenceTimingTests.Presence_appears_at_another_socket_within_two_seconds` (first, after-reconnect) | P1 | red (2) |
| AC2 | Slices | `A_silent_present_tab_drops_out_of_the_others_and_keeps_its_connection` (lowered `PresenceSilence`) | P1 | red |
| AC1 | Arch | `PresenceContractGateTests.The_presence_frames_are_declared_and_serialise_to_their_locked_shapes` | P1 | red |
| AC3 | Arch | `PresenceContractGateTests.No_presence_frame_has_a_member_for_a_name_an_email_or_an_AccountId` | P1 | red |
| AC1, AC3 | Arch | `PresenceContractGateTests.Present_is_equivalent_to_the_Task_read_and_absent_reaches_no_Space_data` | P1 | red |
| AC1 | Slices | `Presence_fans_out_per_recipient_and_never_names_the_recipients_own_Account` | P1 | red |
| AC1 | Slices | `A_new_connection_receives_a_snapshot_of_every_Task_someone_has_open` | P1 | red |
| AC1 | Slices | `A_connection_is_present_on_one_Task_at_a_time_and_leaves_when_it_closes` | P1 | red |
| AC1 | Slices | `A_Viewer_and_an_editor_refused_at_the_bound_are_both_present` (viewer, bound) | P1 | red (2) |
| AC1, AC3 | Slices | `A_present_naming_another_Spaces_Task_is_refused_as_a_Task_that_exists_nowhere` | P1 | red |
| AC1 (NFR-6) | Slices | `A_session_that_sends_present_logs_no_email_or_MembershipId` | P1 | red |
| AC2 | Slices | `A_Member_removed_while_present_is_closed_access_ended_and_leaves_the_others` | P1 | red |
| AC3 (I-16) | Slices | `Presence_in_one_Space_never_reaches_a_socket_in_another_Space_of_the_same_Account` (planted signal) | P1 | red |
| AC3 | Isolation | `ISO-SYNC-PRESENT-FOREIGN-SPACE`, `ISO-SYNC-PRESENT-FOREIGN-TASK-IN-OWN-SPACE` | P1 | pending until 7.5 |
| AC4 | Browser (hub) | `Two_pages_on_one_Task_each_show_the_dot_the_count_and_the_other_persons_name_and_no_email` (email plant) | P1 | red |
| AC4 | Browser | `An_unknown_MembershipId_is_counted_and_re_reads_the_assignees_once` | P1 | red |
| AC5 | Browser | `Cards_show_Presence_visually_and_a_burst_says_nothing` (announcement plant) | P1 | red |
| AC6 | Browser (clock) | `Five_changes_within_the_debounce_say_the_settled_count_once` | P1 | red |
| AC6 | Browser (clock) | `An_arrival_while_typing_is_shown_and_never_said` | P1 | red |
| AC6 | Browser (clock) | `An_arrival_on_another_Task_is_never_announced` | P1 | red |
| AC8 | Browser | `The_page_says_present_on_open_again_after_a_reconnect_and_absent_on_close` | P1 | red |
| AC8 (NFR-3) | Browser (clock) | `The_heartbeat_pings_every_three_seconds_only_while_a_Task_is_open` | P1 | red |
| AC7 | Arch | `Every_rule_that_styles_the_presence_count_uses_the_sans_family_token` | P2 | red |
| AC7 | Arch | `No_element_carries_both_the_presence_count_and_the_meta_type` + its detector plant | P2 | **green, active** (2) |
| AC7 | Arch | `The_presence_indicator_fades_in_through_one_named_keyframe_at_the_quick_motion` | P2 | red |
| AC7 (`:59`) | Arch | `No_keyframe_makes_an_element_carrying_a_colour_token_translucent_but_the_presence_arrive` + its detector plant | P2 | **green, active** (2) |
| AC7 (`:1023`) | Arch | `The_tombstone_and_the_live_avatar_are_sized_from_the_same_tokens` + its detector plant | P2 | **green, active** (2) |
| AC9 (`:315`) | Slices (RACE) | `Two_newcomers_at_49_overlapped_on_the_lock_admit_one_and_refuse_the_other_at_the_bound` | P2 | red |
| AC9 (`:315`) | Slices | `An_Account_already_present_is_served_while_the_newcomer_lock_is_held` | P2 | **green, active** |
| AC9 (`:1202`) | Slices | `A_socket_only_tab_refreshes_its_Session_presence_row` (present, changes) | P2 | red (2) |
| AC9 (`:1202`) | Slices | `The_refresh_on_present_never_inserts_a_missing_Session_presence_row` | P2 | red |

**Not scaffolded (the develop phase's), with the reason:**

- **Registry unit cases (`SyncLeaseRegistryTests`).** The members (`Present`/`Absent`/`OthersOn`) are only recommended (Q11), and
  the registry is internal: a reflection stand-in would guess signatures. The wire cases above hold the behaviour.
- **The purge (AC6 last bullets).** A Space switch closes the panel, so the observable is the client state the purge drops;
  assert it in the dev phase beside `ActiveSpaceStateTests` or `SpaceSwitchCarryOverTests`, where the switch harness lives.
- **Existing gates that must be amended in the same change** (below), the `RefusalBoundaryGateTests` single-caller admission
  of the dispatcher, `LocalisationGateTests` (the new copy in every locale), the spine and conventions notes (AC10): existing
  gates force each, and none can be stated before the member exists without duplicating them.
- **`:842` and `:1002`**: decided by record (close as accepted; re-own to UX), no test.

### Red phase

Every scaffold whose AC is not implemented is committed skipped with `Skip = "red: AC<n> - <why>"`. Seven pass today and stay
active as standing regression gates (marked above): the newcomer-lock fast path, and three Architecture gates with their
detector plants. The two Isolation rows are `PendingUntil: "7.5"` (GATE-003 fails the suite if they are still pending at review).

## Step 4 - Generated scaffolds

| File | Cases | Skipped | Active |
|---|---|---|---|
| `Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Presence.cs` | 13 methods (15 rows) | 12 methods (14 rows) | 1 |
| `Slices/Sync/PresenceTimingTests.cs` | 2 methods (5 rows) | 2 (5 rows) | 0 |
| `Architecture/PresenceContractGateTests.cs` | 3 | 3 | 0 |
| `Architecture/DesignFoundationGateTests.Presence.cs` | 8 | 2 | 6 |
| `Client/DescriptionEditorTests.Presence.cs` | 8 | 8 | 0 |
| `Isolation/IsolationCases.Sync.cs` | 2 rows | pending until 7.5 | - |

**Supporting changes:** `SyncWire` (`Present`, `Absent`, `IsPresenceFor`, `OthersIn`, `ReceivePresenceAsync`,
`PresenceSilenceSetting`); `FakeSyncHub` (Presence as the Host fans it out: one Task per connection, per-recipient full state,
snapshot after welcome, `ConnectAsync(api, page, membershipId)`, `PresentElsewhere`, `PresentOn`); `FakeYelloApi.Presence.cs`
(`SendPresence`); `FakeYelloApi.Sync.cs` accepts `present`/`absent` silently instead of refusing them as unknown, so a
single-page case does not change when the client starts sending them.

### Seed and schema constraints checked

- `SyncWorldAsync` as in 7.3/7.4: Space, one Owner Membership (`UX_Membership_SpaceId_Owner`), one `StatusDefinition`; Tasks
  made through the product satisfy `(SpaceId, StatusId)` and `(SpaceId, ProjectId)`. The Member is an Account the product
  registered, added once (`AK_Membership_SpaceId_AccountId`).
- The I-16 case's Space B: `SeedAssignableSpaceAsync` (Space, Owner Membership, Status) for a registered Owner; the shared
  Account added once to B (`AK_Membership_SpaceId_AccountId`); B's Task through the product.
- `PresenceTimingTests`: both Accounts and the Owner's Personal Space through the product; the Member's Membership written once
  under the Space's key by `TaskWire.AddMemberAsync` (Role by name, never a second Owner).
- `SpacePresence` rows: read, updated and deleted only under the Space's own session context (`OpenForSpaceAsync`, the table's
  BLOCK predicate), keyed `(SpaceId, AccountId)` for Accounts that hold a Membership there; `ExpiresAt` is `datetimeoffset`
  (migration `SpaceBoundaryRefusals`). The race seeds through `SeedCrowdedSpaceAsync` (each `Account` before its `Membership`,
  `FK_Membership_Account_AccountId`, `FK_Membership_Space_SpaceId`) and `RecordPresenceAsync`; the second newcomer is added once
  with `WireDatabase.AddMembershipAsync`.
- The application lock is taken by the test with `sp_getapplock` (Exclusive, Transaction owner) through the class's existing
  `TakeApplicationLockAsync`; no table is written by the hold.

### Findings recorded while writing the scaffolds

- **The catalogue gate is keyed by route, not method.** `IsolationCaseListTests.Every_route_a_frame_reaches_is_mapped_and_its_rows_run_a_socket`
  matches rows on `SyncFrameCatalogue.Equivalents.Values` alone. Mapping `present` to `TaskRoutes.Task` turns red every active
  row on that template, including the PATCH and DELETE rows (about a dozen in `IsolationCases.cs` and `.SeveralSpaces.cs`),
  which `present` is not equivalent to. The dev phase must either make the catalogue and the gate method-aware (GET only), or
  give each of those rows a Sync expectation; the first is the honest one. `SyncCases.Frame` also maps every non-`changes`
  type to `join`: it needs a `present` branch before `SyncFrameRefused(present, …)` can run.
- **The translucency gate could not see keyframes at all.** A keyframe's frames select nothing (`from`, `to`), so
  `TranslucentColourCarriers` never matched them. The widened scan follows each opacity keyframe to the rules that run it. It
  shares the existing scan's limit: opacity on a parent fades a token-coloured child it does not select. Fold it into
  `No_rule_makes_an_element_carrying_a_colour_token_translucent` if the dev phase prefers one gate.
- **The avatar size gate passes today**: the two base rules already agree on `font-size`, `line-height` and `padding-inline`.
  `min-*` is excluded because the tombstone alone holds no initials; if UX wants the floors equal too, widen the property list.
- **The newcomer-lock fast-path case is green today only because no lock exists.** It becomes meaningful the moment the lock
  is added: it fails if the refresh path takes the lock too.
- **The silent-drop P-8 case waits the real 8 s deadline** (about 8-9 s per run), in the timing collection.

### Existing gates the implementation will turn red (amend them deliberately, in the same change)

- `SyncChannelGateTests.The_frame_vocabulary_is_exactly_the_contracts` and `Every_frame_serialises_to_its_locked_shape` (three
  new frames).
- `IsolationCaseListTests.Every_route_a_frame_reaches_is_mapped_and_its_rows_run_a_socket` (see the finding above); GATE-003
  for the two pending rows at review.
- `RefusalBoundaryGateTests.cs:575-580` (the port's single caller) once the dispatcher calls the refresh member.
- `LocalisationGateTests` (new copy in every locale).
- `The_translucency_scan_detects_a_planted_opacity` keeps its `.presence-dot` plant meaning; the product class is
  `.presence-indicator`, so nothing to rename.
- Must stay green unchanged: the timer and polling gates (`No_production_code_runs_on_a_timer_or_as_a_hosted_service`,
  `No_client_file_polls_on_an_interval`), `ClientStaticStateGateTests`, `No_production_code_introduces_a_cache`, the
  reduced-motion gate, `The_card_metadata_row_wraps_and_never_scrolls_sideways`.

## Step 5 - Validation

- Prerequisites: clear ACs, framework configured, environment available (Rancher Docker 29.9.2 ready).
- Every scaffold compiles (0 warnings, 0 errors); every red scaffold is skipped with its AC; no placeholder assertion.
- The five Architecture red cases were activated once and fail for the stated reasons (`SyncFrameTypes declares no Present
  yet.` twice, `Yello.Contracts.Sync declares no PresentFrame yet.`, `No @keyframes presence-arrive.`, `No rule selects
  .presence-indicator__count.`), then restored from saved content in a `finally` and the solution rebuilt.
- No CLI browser session was opened.

### Activation order (riskiest assumption first)

1. **P-8 silent drop:** `PresenceTimingTests.Presence_disappears_from_another_socket_within_ten_seconds` (silent), with
   `A_silent_present_tab_drops_out_of_the_others_and_keeps_its_connection`. This is the dominant finding: the 3 s heartbeat
   plus the 8 s Presence-only deadline is the only design that meets 10 s inside AD-10. If it misses, stop before building UI.
2. **Contract:** the three `PresenceContractGateTests`, then amend `SyncChannelGateTests`.
3. **Registry and dispatcher:** fan-out per recipient, snapshot, one Task per connection, Viewer and bound, foreign Task
   refused, removal, log; then the rest of P-8 (appear, absent, close).
4. **Isolation:** make the catalogue gate method-aware, add `SyncCases.Frame`'s `present` branch, convert the two pending rows,
   then the I-16 two-Space Slices case.
5. **NFR-8:** the newcomer RACE case (with the fast-path case staying green), then the two refresh cases.
6. **Client:** `present`/`absent`/reconnect, the heartbeat, the panel indicator (two pages), the unknown-id re-read, the cards,
   then the three debounce cases.
7. **Gates:** the sans-family gate and the `presence-arrive` keyframe gate once the CSS exists.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and the correction recorded in the Debug Log, not deleted.

## Results of this run

- **Build:** `dotnet build Yello.slnx`: 0 warnings, 0 errors (rebuilt after the activation check).
- **Architecture, whole suite:** 630 total, 625 passed, 5 skipped, 0 failed. New: `PresenceContractGateTests` 3 discovered,
  3 skipped; `DesignFoundationGateTests.Presence` 8 discovered, 6 passed, 2 skipped.
- **Slices,** `--filter-method` on the 15 new methods: 15 discovered, 1 passed, 14 skipped (theories report one skip per
  method), 0 failed. `PresenceTimingTests` 2 discovered, 2 skipped; `ActiveSpaceEndpointTests.Presence` 13 discovered,
  1 passed, 12 skipped.
- **Isolation:** `IsolationCaseListTests` 17 passed (the two pending rows satisfy the list and GATE-003 gates while the
  story is `ready-for-dev`). No new class.
- **Client,** `--filter-method` on the 8 new methods: 8 discovered, 8 skipped.
- No full run (ATDD policy).

**Next workflow:** `bmad-dev-story`.
