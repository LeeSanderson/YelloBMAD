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
storyId: '7.7'
storyKey: '7-7-access-ends-while-the-door-is-still-open'
storyFile: '_bmad-output/implementation-artifacts/7-7-access-ends-while-the-door-is-still-open.md'
atddChecklistPath: '_bmad-output/test-artifacts/atdd-checklist-7-7-access-ends-while-the-door-is-still-open.md'
detectedStack: 'fullstack'
generationMode: 'ai-generation'
executionMode: 'sequential (unattended run; every suite shares one build and the Slices engine)'
generatedTestFiles:
  - 'tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.AccessEnded.cs'
  - 'tests/Yello.Tests.Architecture/AccessEndedClientGateTests.cs'
  - 'tests/Yello.Tests.Architecture/ColorTokenContrastTests.UsedPairs.cs'
  - 'tests/Yello.Tests.Architecture/ColorTokenContrastTests.cs (made partial)'
  - 'tests/Yello.Tests.Architecture/DesignFoundationGateTests.DescriptionEditorReadonly.cs'
  - 'tests/Yello.Tests.Architecture/RoleReconcileTests.cs (one case added)'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.AccessEnded.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.Demotion.cs'
  - 'tests/Yello.Tests.Client/DescriptionEditorTests.TaskDeletedWhileOpen.cs'
  - 'tests/Yello.Tests.Client/FakeSyncHub.cs (Close(page, code, reason))'
  - 'tests/Yello.Tests.Client/FakeYelloApi.TaskDeleted.cs (SendTaskDeletedToThePresent)'
inputDocuments:
  - '_bmad-output/implementation-artifacts/7-7-access-ends-while-the-door-is-still-open.md'
  - '_bmad-output/test-artifacts/atdd-checklist-7-6-reconcile-after-a-disconnection.md'
  - '_bmad-output/test-artifacts/test-design-qa.md'
  - '_bmad-output/test-artifacts/test-design-architecture.md'
  - '_bmad-output/planning-artifacts/epics.md'
  - '_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md'
  - '_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md'
  - '_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md'
  - '_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/DESIGN.md'
  - 'tests/TESTING-CONVENTIONS.md'
  - '_bmad/tea/config.yaml'
---

# ATDD Checklist - Epic 7, Story 7.7: Access ends while the door is still open

## Story summary

As someone whose access is removed or reduced mid-edit, I want to be told at once and keep what I typed, so revocation is
honest and nothing written after it reaches a Space I have left. Requirements: **FR-34** (live-session half), the
live-session clauses of **FR-13** and **FR-14**, **NFR-2** (live clause; 7.8 gates the second), **UX-DR10**, **UX-DR30**,
**UX-DR31**, **UX-DR38**, **UX-DR39**, with FR-23, AD-8/9/10, V-4, V-5, V-6, V-8, V-11, V-12, X-7 and X-10. The server half
(V-4..V-9) exists since 7.3; this story's scaffolds are mostly the client half and the server gaps the ledger handed it.

## Step 1 - Preflight

- Story `ready-for-dev`, 12 ACs, testable. No progress file existed for this story: Create mode.
- Stack: fullstack (.NET 10 Host + Blazor WebAssembly). xunit.v3, Testcontainers SQL Server (Slices, Isolation,
  Revocation, Client), Playwright for .NET (Client), Mono.Cecil and the CSS corpus (Architecture).
- `tea_use_playwright_utils: false`; no `project-context.md`. Planning inputs loaded from the orchestrator's paths.
- Reused: `ActiveSpaceEndpointTests` sync world (`SyncWorldAsync`, `JoinedEditorAsync`), its lock helpers
  (`TakeApplicationLockAsync`, `MembershipsLockOf`, `TaskWire.WaitUntilBlockedOnALockAsync`), `AccountDeletionWire`,
  `MailDrop`/`InvitationWire`, `PublishesNaming`; `FakeYelloApi` (`CloseSync`, `KeepSyncDown`, `ArrivalRefusals`,
  `HoldSpaceReadAsync`, `HoldChangesFrameAsync`, `SendPresence`), `FakeSyncHub` (`PresentElsewhere`, `Insert`, `EndTask`,
  `HoldEveryChangesFrame`), `KeyboardHarness.WaitForFocusAsync`; `CssCorpus`, `WcagContrast`, the contrast palettes.

## Step 2 - Generation mode and stand-ins

AI generation from the story and documents; no recording. Names the story only recommends are not reflected on; the
scaffolds assert behaviour. These are the stand-ins develop must confirm or replace:

| Stand-in | Where | Replace with |
|---|---|---|
| Copy constants `AccessEndedCopy` ("Access ended." - fixed), `NotSavedCopy` ("Your text below was not saved."), `DismissLabel` ("Dismiss"), `DeletedNoTextCopy` ("This Task was deleted.") - Q4 recommended | `DescriptionEditorTests.AccessEnded.cs`, `.TaskDeletedWhileOpen.cs` | the strings in `ClientCopy.resx` if Q4 is decided otherwise |
| Banner locator: the `[role='alert']` whose text starts "Access ended." | `DescriptionEditorTests.AccessEnded.cs` (`Banner`) | the real surface's selector if it differs |
| Retained field locator `textarea.description-editor[readonly]` | `Retained` constant | the real element if the variant is a class |
| In-panel narration: an `[role='alert']` (or `aria-live="assertive"`) inside `[role='dialog']` carrying the Viewer copy | `DescriptionEditorTests.Demotion.cs` | Q2's real carrier |
| Focus target on demotion: any element inside `section.task-detail__description` in the dialog | `.Demotion.cs` | the real `tabindex="-1"` region if narrower |
| Retained-text panel found by its copy; dismissal button "Dismiss" | `.TaskDeletedWhileOpen.cs` | the real panel's role/selector |
| `FakeYelloApi.SendTaskDeletedToThePresent` (sends on the open socket whether or not joined) | `FakeYelloApi.TaskDeleted.cs` | keep; it models Q6 (a). Fold into `SendTaskDeleted` if develop prefers one method |
| Removal learned while disconnected = `KeepSyncDown` + `ArrivalRefusals[space] = 404` (no new fake) | `.AccessEnded.cs` | keep unless the probe reads another route |
| `RecordWhatFollowsTheBanner` / `LogNarrationAndFieldRemoval` page recorders | the two partials | keep; correct the banner text test if the banner's first text differs |
| Readonly CSS markers `[readonly]`, `:read-only`, `description-editor-readonly` | `DesignFoundationGateTests.DescriptionEditorReadonly.cs` | narrow to the one chosen |

## Step 3 - Strategy

Levels follow TESTING-CONVENTIONS and the test design: server behaviour in Slices, on `ActiveSpaceEndpointTests`'s one
database (no new engine, no new fixture); markup, CSS and contrast in Architecture; the person's experience in the Client
browser suite as partials of `DescriptionEditorTests` (no new browser fixture class). Revocation and Isolation: no new
row - no new route appears (AC9 reuses `task-deleted`); both suites must stay green, and V-9 (`SyncOrdering`, BurnIn 100x)
is unchanged.

| AC | Scenario | Level | Priority | Today |
|---|---|---|---|---|
| AC3 (V-5) | Unsent text across a removal reaches the Space by no later socket (reconnect 404, no row) | Slices | P0 | **green** |
| AC7 (V-6) | Admitted before the removal, read by a remaining Member over REST after it | Slices | P0 | **green** |
| AC9 (V-12) | `task-deleted` reaches a present Viewer connection that never joined | Slices | P1 | red |
| AC11 (Q7) | Account deletion refused part-way leaves the Account's socket open and serving | Slices | P1 | red |
| AC11 | An idle socket closes `4401` when its Session expires | Slices | P1 | red |
| AC11 | The Invitation accept queues on the Memberships lock ahead of a Space deletion | Slices | P1 | red |
| AC11 (Q9) | Registration and Space creation publish the Owner Membership | Slices | P2 | red |
| AC4 | Readonly variant: page ground, muted text, revoked edge (3-row theory) | Architecture | P1 | red |
| AC4 | Readonly variant never danger, never moves | Architecture | P1 | red |
| AC4 | A component renders the description field `readonly` | Architecture | P1 | red |
| AC4 | No description field is `inert` or `disabled` | Architecture | P1 | **green** |
| AC4 | Matcher oracle (planted markup) | Architecture | P1 | **green** |
| AC4 (Q8) | The three used pairs at 3:1 in both palettes | Architecture | P0 | **green** |
| AC4 (Q8) | Used-pair oracle (planted vanishing edge) | Architecture | P0 | **green** |
| AC5 (Q11) | A drop whose narration never renders is applied after the bound | Architecture | P0 | red |
| AC1/AC3 (V-4/V-5) | 4403 mid-sentence: focused banner, own unsent text readonly, nothing more sent | Client | P0 | red |
| AC2 | Burst then 4403: nothing of the Space rendered or said after the banner (recorder oracle) | Client | P0 | red |
| AC4 (X-10) | Readonly, keyboard-focusable, select-all, revoked edge / muted / page ground in both themes | Client | P1 | red |
| AC8 (X-7) | Banner focused, `tabindex=-1`, said once assertively, persists, precedes field; Dismiss keeps field; no Space name | Client | P1 | red |
| AC3 | Nothing unsent: banner alone | Client | P1 | red |
| AC1 (Q5) | 4401 on the channel: sign-in with the reason, never "Access ended." | Client | P1 | red |
| AC6 | Removed while disconnected: banner with the text, never "could not be sent" or "sent", no `changes` | Client | P0 | red |
| AC5 (V-8) | 4409 + Viewer welcome: narration in the panel before the field goes, rendered text focused, unsent shown not saved, nothing sent | Client | P0 | red |
| AC5 (Q11) | A REST Role older than the channel's welcome never overrides it | Client | P2 | red |
| AC9 | Another page's deletion: card off, panel closed, unsent text readonly, focus held, Esc/outside ignored, Dismiss -> column | Client | P1 | red |
| AC9 | A present Viewer is told; Dismiss -> column | Client | P1 | red |
| AC9 | A Board reread missing the open Task states the deletion | Client | P2 | red |

### Not scaffolded (develop's, with reason)

- **AC10** (`MembershipRow` empty picker, `SpaceHome` empty narration region): P2 small surfaces whose setup lives in
  `MembershipSectionTests` and the Space-home classes; develop adds one case to each existing class.
- **AC11 presence race** (`:853`): the hold point is inside the presence register's own statement, which does not take
  the Memberships lock yet; develop forces it on `LCK_M_%` once the Shared lock exists, in `ActiveSpaceEndpointTests.Presence.cs`.
- **AC11 after-commit proof** (`:832`): needs a test subscriber in the Host process; the Slices harness runs the Host out of
  process. Develop chooses the seam (or records the limit) and plants "publish before commit".
- **AC6 Session identity on the buffer** (`:1290`): no observable browser difference a fake can force; develop unit-tests it
  where it lands (Architecture, which references the client).
- **AC1 per-tab delivery**: a tab on another Space has no socket for the ended Space, so nothing reaches it by
  construction; the existing Space-switch cases cover the socket's closure.
- **The `RoleReconcileTests` ordering case for Q11**: the stamp API does not exist; the browser case asserts the
  behaviour. Develop adds the unit case against the real member.
- **The purge-order plant and the resend plant** are product-side plants develop runs once while activating AC1/AC2
  (restored in a `finally`), recorded in the Debug Log.

## Red phase

Every scaffold whose AC is not implemented is committed skipped with `Skip = "red: AC<n> - <why>"`. Seven cases are active
today as standing regression gates (two Slices, five Architecture). The build and the suite stay green.

## Step 4 - Files

| File | Cases | ACs | Today |
|---|---|---|---|
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.AccessEnded.cs` | 7 facts: 5 skipped, 2 active | AC3, AC7, AC9, AC11 | 2 green |
| `tests/Yello.Tests.Architecture/DesignFoundationGateTests.DescriptionEditorReadonly.cs` | 3-row theory + 1 fact, skipped | AC4 | red |
| `tests/Yello.Tests.Architecture/AccessEndedClientGateTests.cs` | 3 facts: 1 skipped, 2 active | AC4 | 2 green |
| `tests/Yello.Tests.Architecture/ColorTokenContrastTests.UsedPairs.cs` | 2 facts, active | AC4 | green |
| `tests/Yello.Tests.Architecture/RoleReconcileTests.cs` | +1 fact, skipped | AC5 | red |
| `tests/Yello.Tests.Client/DescriptionEditorTests.AccessEnded.cs` | 7 facts, skipped | AC1, AC2, AC3, AC4, AC6, AC8 | red |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Demotion.cs` | 2 facts, skipped | AC5 | red |
| `tests/Yello.Tests.Client/DescriptionEditorTests.TaskDeletedWhileOpen.cs` | 3 facts, skipped | AC9 | red |

Fake additions (AC12) are additive; no existing case changes behaviour: `FakeSyncHub.Close(page, code, reason)` queues the
close behind every frame already sent to the page (so a burst then a close arrive in order);
`FakeYelloApi.SendTaskDeletedToThePresent(taskId)` sends `task-deleted` on the open socket whether or not the page joined.
Documenting them in TESTING-CONVENTIONS ("Access ending - added by story 7.7") is develop's (T8).

### Seed constraints checked

- `UX_Membership_SpaceId_Owner` (filtered unique on the Owner row): the part-way refusal demotes the Owner to Admin
  **before** promoting the deleting Account, in one held transaction under the Space's key; the RLS update predicate admits
  a row that keeps its Space; Roles stored by name (`Admin`, `Owner`).
- The deleting Account's Personal Space is deleted over the wire first (`AccountDeletionWire.OwnedSpacesIn`), as the
  existing `Sign_out_and_Account_deletion_end_every_connection_of_the_Account` does, so the refusal comes from the raced
  Space only.
- Invitations are issued and accepted through the product (`IssueAsync`, `MailDrop`, `InvitationWire.TokenIn`,
  `AcceptAsync`); the joiner is registered through the product (`RegisteredAndSignedInAsync`).
- Tasks, Memberships and description rows come from the product (`TaskThroughTheProductAsync`,
  `wire.AddMembershipAsync`, real `changes` frames); `TaskDescriptionChange` rows are counted under the Space's session
  context (`FK_TaskDescriptionChange_Task_SpaceId_TaskId`).
- The Session-expiry case sets `Session__Lifetime` to `00:00:20` (a `hh:mm:ss` value, as `ReadLifetimeSetting` requires) on a
  per-case `HostProcess`, not the pool.
- Client fakes: `FakeColumn.Total` is decremented with the removed Task so a reread's totals agree.

## Findings

1. **Dominant: the client has no invalidation path at all.** A `4403`/`4401` only sets `SyncStatus.Ended`; nothing purges,
   announces, records the last keystrokes or keeps the text `readonly`. Eleven of the twelve browser scaffolds sit on that
   one path, and the purge-before-announce case (AC2) tests the riskiest assumption: that the text can be captured before
   the one purge and nothing queued renders after the banner.
2. A disconnected client cannot hear "access ended" (AC6): a refused upgrade looks like any failed socket; the scaffold
   uses the Space read's `404` as the only signal, so it fails until the probe exists.
3. Server: Account deletion ends connections before its first leave (`DeleteAccountHandler`), so a refusal part-way has
   already closed every tab with a final code; the scaffold forces that refusal on the Memberships lock.
4. The used contrast pairs pass today (7.03/5.81, 5.90/6.29, 8.55/4.27); the page and card grounds are so close (~1.1:1)
   that a vanishing edge fails both, which the oracle now states.
5. The composed unsent-text path and the admitted-before read are already held by the server (green gates).

### Existing tests the implementation will turn red (amend in the same change, recorded in the Debug Log)

- `DescriptionEditorTests.Reconnect.Access_ending_during_the_reconnect_resends_nothing_and_is_not_the_failure_state`
  (expects the text as `<p>` and no banner): replaced by `Removed_while_disconnected_resolves_to_access_ended…` and the
  4403 cases (AC6).
- `DescriptionEditorTests.A_Role_reread_lower_swaps_the_editor_for_the_text_in_place`: amend to the narration-first order.
- `DescriptionEditorTests.ConcurrentEditing.A_deleted_Task_is_stated_in_the_region_and_the_unsent_text_is_kept`: asserts the
  dialog stays open; AC9 closes the Task panel and opens the retained-text panel.
- `RoleDropTests` cases that expect the narration in the layout while a Task panel is open (Q2 moves it into the panel).
- `LocalisationGateTests` (new resx keys in every culture), `DesignFoundationGateTests.DescriptionEditor` and
  `DescriptionMotion` (Trap T5/T6) if the readonly rule trips them.

## Step 5 - Validation

- Every scaffold compiles; `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- One scaffold of mine was wrong before commit and corrected: the used-pair oracle expected one problem; a planted edge at
  the page ground also fails on the card ground (~1.1:1 apart), so it expects the two dark revoked-edge pairs.
- No new test project, package, container-backed class or fixture type.

## Activation order

1. Client `A_burst_ending_in_4403_discloses_nothing_of_the_Space_after_the_banner` (riskiest: capture before the one purge,
   purge before announce), with the product-side plant (announce first) turning it red once.
2. Client `Removal_mid_sentence_shows_the_banner_and_the_unsent_text_readonly_and_sends_nothing_more`, then
   `Access_ending_with_nothing_unsent_shows_the_banner_alone` and `A_session_ended_close_lands_on_sign_in…`.
3. Architecture `AccessEndedClientGateTests.A_component_renders_the_description_field_readonly`, the readonly CSS gates,
   then Client `The_revoked_field_is_readonly…` and `The_banner_is_focused…`.
4. Client `Removed_while_disconnected_resolves_to_access_ended…` (the probe).
5. Architecture `A_drop_whose_narration_never_renders…`, then Client demotion and the REST-ordering case.
6. Slices `A_Task_deletion_tells_a_present_connection_that_never_joined`, then the three Client Task-deleted cases.
7. Slices AC11: the Account-deletion refusal, the accept lock, the Session expiry, then Q9's publishes.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and
the correction recorded in the Debug Log, not deleted.

## Results

- `dotnet build Yello.slnx`: 0 warnings, 0 errors.
- Architecture, whole suite: 644 total, 640 passed, 4 skipped (the new red cases), 0 failed.
  - `ColorTokenContrastTests` used pairs: 2 discovered, 2 passed.
  - `AccessEndedClientGateTests`: 3 discovered, 1 skipped, 2 passed.
  - `DesignFoundationGateTests` readonly: 2 discovered (theory + fact), 2 skipped.
  - `RoleReconcileTests` bounded narration: 1 discovered, 1 skipped.
- Slices, filtered to the seven new methods: 7 discovered, 5 skipped, 2 passed, 0 failed
  (`artifacts/test-runs/7-7-access-ends-while-the-door-is-still-open-atdd-slices.log`).
- Client, filtered to the twelve new methods: 12 discovered, 12 skipped, 0 failed
  (`artifacts/test-runs/7-7-access-ends-while-the-door-is-still-open-atdd-client.log`).
- Revocation and Isolation: no row added or changed; not run (no route or row changed).
- Full runs: 0.
