---
baseline_commit: e0ee44f8b08281f97f3ac96e9dc807ef7c2b10d4
---

# Story 7.7: Access ends while the door is still open

Status: done

Epic: 7 — Write the same Task at the same time, and lose access the moment access ends (the seventh of eight stories)
Story key: `7-7-access-ends-while-the-door-is-still-open`

**Requirements owned.** Story Coverage Index and FR map (`epics.md:327`, readiness report `:513`): **FR-34** (live-session half, with 7.8), the live-session clauses of **FR-13** and **FR-14** (readiness `:492-493`), **NFR-2** (live-session clause, 1 s; 7.8 gates the timing), **UX-DR10** (`description-editor-readonly`), **UX-DR30** (the FR-34 interruption cluster), **UX-DR31** (lease invalidation as a purge trigger), **UX-DR38** (permission changes assertive, per-tab filter), **UX-DR39** (focus destinations for remote events). Also carried:

- **FR-23** (`epics.md:2701-2704`): a Task deleted while open.
- **AD-8, AD-9, AD-10, AD-11, AD-14** (`ARCHITECTURE-SPINE.md:132-167`, `:183`), and **The FR-34 path** (`:396-415`).
- **PRD FR-34** (`prd.md:579-590`). Note the consequence the epic AC omits: "On demotion to Viewer … unsynchronised changes made before the demotion are not applied."
- **Test design** (`test-design-qa.md`):
  - **V-4** (`:283`, **P0**, INT): removal mid-edit, lease invalidated, editor ends, ≤ 1 s, unprompted.
  - **V-5** (`:284`, **P0**): unsynchronised local changes not applied after removal.
  - **V-6** (`:285`, **P0**): changes admitted before invalidation are retained.
  - **V-7** (`:286`, **P0**): a delayed or retried frame on an invalidated lease is discarded, not queued, not persisted.
  - **V-8** (`:287`, **P0**): demotion to Viewer ends editing, read access continues.
  - **V-9** (`:288`, **P0**, R1, score 9): both orderings forced across the removal commit. Delivered by 7.3 (`ActiveSpaceEndpointTests.SyncOrdering.cs`, `BurnIn 100x`); must stay green.
  - **V-11** (`:351`, P1): Space deletion and Account deletion terminate live sessions.
  - **V-12** (`:352`, P1): Task deletion terminates the editing session with a deleted reason, not a silent drop.
  - **X-7** (`:357`, P1, E2E): permission-change notices via ARIA live regions.
  - **X-10** (`:368`, P1, E2E): the revoked editor is `readonly` with the `revoked-edge` border, text legible and selectable.
  - The NFR-plan row "Reliability — revocation" is **P0** (`test-design-qa.md:205`).
  - The server half of V-4…V-9 exists since 7.3 (revocation suite Sync step, `RevocationCases.Sync.cs`; `SyncOrdering` cases). **7.7 owns the client half** of V-4, V-5, V-8 and V-12, and X-7/X-10. **7.8 owns the timing gate** (both NFR-2 clauses measured, 100% of cases).
- **UX**: `EXPERIENCE.md:99-109`, `:158-168`, `:227-244`, `:271`, `:380-405`, `:518-529`; `DESIGN.md:25`, `:40`, `:245-256`, `:323`, `:337`, `:472-482`, `:496`, `:501`, `:519`.

**Not in scope, so later stories own it:**

- The revocation suite's timing gate: both NFR-2 clauses measured against sessions holding unsynchronised edits, 100% of cases, and the poller/cache falsifications (7.8).
- Applying another person's Task changes live on the Board (epic 7, unchanged since 7.6).

## Ledger entries carried in (`deferred-work.md`)

Every open entry whose owner names story 7.7 is decided here. The dev phase updates **each** ledger line with its outcome (CLOSED, RE-OWNED or ACCEPTED), dated, with the test or the reason. Line numbers are as of `e0ee44f`.

| Ledger line | Severity | Entry | What 7.7 does |
|---|---|---|---|
| `:24-28` | low | `revoked-edge` on `surface-page`/`surface-card` and `focus-ring` on `surface-page` are used but in none of the 18 gated contrast pairs (re-owned to 7.7, which ships `description-editor-readonly`) | **Close the exposure, re-own the amendment** (AC4, Q8). Add a separately named gate asserting the three used pairs at ≥ 3:1 in both themes, with a planted-value oracle, and leave the 18-pair gate and its count untouched. Folding them into UX-DR7's table is a UX-DR7 amendment: re-own that half to **UX**. |
| `:706-707` | medium | UX-DR31: lease invalidation as a purge trigger, and purge-before-announce | **Close** (AC2). |
| `:721-722` | medium | Running `ActiveSpaceState`'s purge from the invalidation (Space deletion) | **Close** (AC1, AC2). A Space deletion closes `4403` and takes the same path as a removal. |
| `:797` | low | The Invitation accept publishes; "7.7 subscribes" | **Close** (AC11). The subscriber exists since 7.3 (`SyncLeaseInvalidation`); a new Member holds no lease, so there is nothing to invalidate. 7.7 makes the accept take the Memberships lock so a concurrent Space deletion sees the new Member (`:1214`). Record it. |
| `:832` | low | The `MembershipChanged` tests count publishes but do not prove "after commit" | **Close** (AC11). A Slices case with a test subscriber that, on delivery, reads the Membership on a fresh connection and sees the committed change; validated against a plant (publish moved before the commit turns it red). |
| `:833` | low | Space creation and registration insert the Owner Membership without a publish | **Decide** (Q9). Recommended: publish through commit hooks wired into both units of work, so AD-9 holds literally. |
| `:834` | low | An open Role picker whose options vanish after a Role re-read shows Change/Cancel with no radios | **Close** (AC10). |
| `:835` | low | Space home's narration region can render, empty, above a refusal | **Close** (AC10). |
| `:853` | low | A removed Account's in-flight request can re-insert its presence row, or fail its refresh as a `500` | **Close** (AC11). |
| `:901` | low | A Role change reaches an open tab only on its next request; the push must call `ActiveSpaceState.ReconcileAsync` | **Close** (AC5). 7.6's review already reconciles from every `welcome`; 7.7 proves the demotion path end to end (4409, reconnect, Viewer `welcome`, narration, rendered text). 7.8 proves the 1 s. |
| `:902` | low | A drop discards text typed in an open create or rename field | **Re-own to UX** (Q10). |
| `:908` | low | Answers arriving out of order across requests can apply a stale Role | **Close** (AC5, Q11). |
| `:910` | low | The Role narration holds a request's answer until it renders, with no bound | **Close** (AC5). |
| `:960` | low | The Offer indicator and the "declined" statement are read, never pushed | **Re-own to Lee** (Q12). |
| `:1187` | low | When the Role is lowered mid-session, unsent local text stays shown and is dropped on close | **Close** (AC5). |
| `:1211` | medium | Account deletion ends the Account's connections before its commit; a deletion that then fails has closed every tab with a final code | **Close** (AC11, Q7). |
| `:1214` | low | Space deletion reads its Members without the Memberships lock | **Close** (AC11). |
| `:1221` | low | The Session's expiry is checked only when a frame arrives | **Close** (AC11). |
| `:1226` | low | The editor replica's purge registration is not noted | **Close** (AC11): `ActiveSpaceState`'s remarks list every purge holder as it is today (the list is stale; see "What already exists"). |
| `:1250` | low | When `CanEdit` turns false the last unrecorded keystrokes are dropped and the listeners stay attached | **Close** (AC3, AC5). |
| `:1290` | low | The description buffer records no Session identity and checks none before a drain | **Close** (AC6). |
| `:1305` | low | Presence stays unknown (indicators hidden) after the channel ends for good, until the next purge | **Close** (AC2): a final close now always runs the purge (`4403`) or the Session end (`4401`), so the state does not outlive it. |

Already closed, for the record: `:1203` (closed at the 7.3 review). Related and **not** 7.7's: `:1216`, `:1228`, `:1275`, `:1299` (7.8); `:1266` (`RefreshAsync` and a Space cascade, sweep) is likely closed by AC11's presence change: if so, add a dated note to it rather than changing its owner silently.

## What already exists — do not rebuild it

| Concern | Where it lives today | What 7.7 does with it |
|---|---|---|
| Server invalidation | `Yello.Host/Sync/SyncLeaseInvalidation.cs:19` → `SyncLeaseRegistry.Invalidate` (`:191-206`): marks leases pending on the publishing thread, then `DecideAsync` (`:272-329`) reads the Membership once: gone → `4403 access-ended`, other Role → `4409 role-changed`, same → re-issue. Exceptions end `4503`. | Unchanged. The server already ends the session within one DB read of the commit. |
| Server write defence | `DescriptionAdmission.cs:30` takes the Memberships lock Shared and re-reads the author (`TaskDescriptionStore.cs:17-21`); a frame on a pending lease waits (`SyncConnection.cs:275-279`) and is dropped unanswered if the lease ends. | Unchanged. This is why unsent text never reaches the Space (V-5, V-7). |
| Close codes | `Yello.Contracts/Sync/SyncCloseReasons.cs`: `4403`, `4401`, `4409`, `4503`, `4400`, `4408`. No `access-ended` frame exists. | Reuse. **No new frame is needed for removal** (Q3). |
| Revocation suite, Sync step | `tests/Yello.Tests.Revocation/RevocationCases.Sync.cs` (`SyncEnded.Pushed`/`OnTheNextFrame`, `SyncWatch`): 14 rows, none pending. | Unchanged; must stay green. 7.8 adds the timing. |
| Ordering seam (R1/B1) | `ActiveSpaceEndpointTests.SyncOrdering.cs:51`, `:113`, `:167`, `:229`, `:272` (Memberships lock + `LCK_M_%`, `BurnIn 100x`). | Unchanged; must stay green. |
| Task deletion push | `TaskDeletionPublisher` → `SyncTaskEnd.OnTaskDeleted` → `SyncLeaseRegistry.EndTask` (`:240-256`) → `task-deleted { taskId }` to **editing leases only** (`SyncConnection.cs:121-135`). | Extend to connections **present** on the Task (AC9, Q6). |
| Account end | `ISyncSessions` → `SyncLeaseRegistry.EndAccount` (`:225-231`), `4401`. Sign-out calls it after its commit (`SignOutHandler.cs:32-38`); Account deletion before anything commits (`DeleteAccountHandler.cs:58`). | Fix Account deletion's order (AC11). |
| Client close handling | `Yello.Client/Sync/SyncSockets.cs:220-239` (`EndsForGood`: 4403, 4401; `ReconnectsAtOnce`: 4409, 4503); `SyncConnection.ConnectAndReadAsync` `:381-438` (after the read loop: `_presence.Forget()`, `link.Settle(null)`); `SyncReconnect.RunAsync` `:40-55` (`Final` → `status.Ended()`). **Nothing purges, nothing announces, `SessionEndedAsync` is not called on 4401.** | The new access-ended path (AC1, AC2). |
| Role from the channel | `SyncConnection.cs:401-406`: every `welcome` calls `_activeSpace.ReconcileAsync(spaceId, role, token)` (fire and forget). 4409 reconnects at once (`SyncReconnect.cs:119-126`). | The demotion path rides this (AC5). |
| Space purge | `Spaces/ActiveSpaceState.cs`: `RegisterPurge` `:139`, `Navigating` `:155-168`, `Purge` `:175-208` (synchronous, no reason, no announce step), `ReconcileAsync` `:265-293`, `DropAsync` `:394-422` (awaits the narrator with **no timeout**). Remarks `:33-57` list holders, **stale**: missing `SyncConnection`, `SyncStatus`, `TaskPresence`, `TaskChanges`, `DescriptionBuffer`, `OwnershipOfferState`, `TaskDetail.PurgePresence`, `BulkMoveBar`, `InvitationSection`, `MembershipSection`, `OwnershipSection`, `SpaceDefaultStatusSection`, `StatusDeltaEditor`. | Add the invalidation trigger without a second mechanism (AC2). Fix the remarks (`:1226`). |
| Purge-before-announce precedent | `Sessions/SessionState.cs` `EndAsync` `:207-269`: signed out, cancel in-flight, await every purge, then announce in a `finally`. | The model for AC2. |
| Editor | `DescriptionEditor.razor` (textarea only while `Editing`, `:45-53`; otherwise `<p class="task-detail__description-text">` `:65-68`; deleted state `:55-58`; status `<p role="status" aria-live="polite">` `:38`). `.razor.cs`: `Editing` `:104-105` (`CanEdit && … && State != Ended`); **no `OnParametersSet`**; `OnAfterRenderAsync` `:227-236` sets `_attached=false` without `Record()` or JS `detach`; `StatusChanged` `:295-317` calls `Detach()` without `Record()`; `DisposeAsync` `:156-186`; `DeletedAsync` `:278-293` (no focus). **No `readonly` state exists anywhere.** | AC3, AC5, AC9. |
| Editor session and buffer | `DescriptionSession.cs` (750 lines): `Settle` `:557-593` withdraws a `refused` batch silently when `_unconfirmed == 0` ("the Role lowered", `:570-571`); `Fail` `:458-474`; `Discard` `:270-275`; `Deleted` `:613-629`. `DescriptionBuffer.cs` (135): keyed by TaskId, checks SpaceId only (`:67-79`), purged by both purges (`:53-58`). | AC3, AC5, AC6. |
| JS field module | `wwwroot/js/description-editor.js` (records after rAF or a 100 ms timeout, `:31-49`; `attach`/`detach`). | Record before every detach (AC3). |
| Role narration | `Components/RoleNarration.razor` (`<p class="role-narration" role="status|alert" tabindex="-1">` `:24`, in `Layout/MainLayout.razor:39`; `NarrateAsync` `:108-124` unbounded; `FocusBeforeRemovalAsync` `:134-156` focuses only inside `[data-role-gated]`); `wwwroot/js/role-narration.js` `recoverFocus` `:12-29`; `Sessions/YelloApiHandler.cs:86-91` awaits `ReconcileAsync` before returning a response. The description editor is **not** inside `[data-role-gated]` (`TaskDetail.razor:324-327`), so on demotion focus recovers to the narration outside the `aria-modal` dialog. | AC5. |
| Alert pattern | `Components/InlineErrorRegion.razor:22` (`role="alert"`, `tabindex="-1"`, focused on first render). | Reuse for the banner (AC2). |
| Board and Task deletion | `BoardView.razor.cs` `Deleted`/`Departed` `:577-618` (own delete: polite "Task deleted.", focus to the column via `_focusColumn`/`_focusColumnRequests`), `Close` `:184-196`, `ReturnFocusFromPanel` `:201-213`; `BoardColumn.razor:48-58` (`<section class="board-column" tabindex>`, focused at `:362-369`); `BoardView.Keys.cs`. A remote `task-deleted` reaches only the editor link (`SyncInbound.cs:101-104`, `:153-159`); the card stays, the panel stays open, dismiss returns focus to the stale card. A Board reread that drops the open Task makes the panel vanish with `_openTaskId` left set (`OpenTask` `:136-152`; `BoardView.Paging.cs:316`). | AC9. |
| Live regions | Board: `LiveAnnouncement` (`BoardView.razor:75`), `board__notice` (`:109`), `SyncNotice` (`:111`). Panel: refusal (`TaskDetail.razor:83`, `:339`), Presence `LiveAnnouncement` (`:343`), editor status (`DescriptionEditor.razor:38`). **No assertive region in the Board or the panel.** | AC2 clears them; AC2/AC5 add the assertive carriers. |
| Copy | `ClientCopy.resx`: `TaskDeletedWhileEditing` (`:2194`), `DescriptionNotSent` (`:2206`), `RoleNarration*` (`:718-731`), `SpaceSettingsNoLongerAvailable` (`:710`), `SessionEnded` (`:157`), `NotAvailable` (`:168`). **No "Access ended." key.** `ReconnectionClientGateTests` `:35-57` bans "held", "saved", "retrying", "connection lost" in connectivity copy. | AC2, Q4. |
| Tokens and CSS | `tokens.css`: `--revoked-edge` `:57`, `--revoked-edge-light` `:78`, overrides `:121`, `:142`. **No component uses it.** `components.css:1325-1387` (`.description-editor*`). `DesignFoundationGateTests.DescriptionEditor.cs` matches any compound selector containing `.description-editor` (`DesignFoundationGateTests.Board.cs:82-88`) and pins its hairline border; `DesignFoundationGateTests.DescriptionMotion.cs:26` bans transitions in the region. | AC4 (Trap T5). |
| Client fakes | `FakeYelloApi.Sync.cs`: `CloseSync(code, reason)` `:181-188`, `CloseTheNextSocket` `:100`, `DropSync`, `KeepSyncDown`, `SendRawSync`, welcome Role from `Roles[spaceId]` `:259`. `FakeYelloApi.TaskDeleted.cs` `SendTaskDeleted`. `FakeSyncHub.cs`: `Drop`, `KeepDown`, `BringUp`, `EndTask` `:336`, **no close-with-code control**. | Add `hub.Close(page, code, reason)` (AC12). |
| Tests that assert today's behaviour | `DescriptionEditorTests.Reconnect.cs:496-527` `Access_ending_during_the_reconnect_resends_nothing_and_is_not_the_failure_state` (expects the text as `<p>`, neither NotSent nor Sent); `DescriptionEditorTests.cs:329` `A_Role_reread_lower_swaps_the_editor_for_the_text_in_place`; `DescriptionEditorTests.ConcurrentEditing.cs:222` (deleted state, dialog stays open); `RoleDropTests.cs` (`:126`, `:162`, `:334`, `:437`, `:475`, REST reread only). | Amend deliberately (Debug Log), never delete. |

## Story

As someone whose access is removed or reduced while I am mid-edit,
I want to be told immediately and to keep what I typed,
So that revocation is honest rather than silent, and nothing I wrote after it reaches a Space I have left.

## Acceptance Criteria

1. **Removal reaches an open editor within a second, without the person acting** (FR-34, FR-14, NFR-2 live, AD-8, AD-9; V-4; ledger `:721`).
   - When a Membership is removed (by an Owner or Admin, by leaving in another tab, by Space deletion), `MembershipChanged` publishes after the commit, the lease is invalidated, the connection closes `4403 access-ended`, and the client enters the **access-ended** state (AC2, AC3) with no user action. Within **1 second** of the commit is the budget; 7.8 gates it. 7.7 adds no delay on the client: the transition from the close to the banner runs without `Task.Delay`, timers or a network round trip.
   - A `4401 session-ended` close (sign-out elsewhere, Account deletion, Session expiry) runs `SessionState.SessionEndedAsync()` exactly as a REST `401` does (purge, then the sign-in route with the reason). It is **not** "Access ended." (Q5).
   - The notice is delivered only in the tab whose active Space matches (UX-DR38, `EXPERIENCE.md:385`). A tab on another Space has no socket for the ended Space and says nothing; its switcher learns at its next read. The copy carries no Space name in any tab.
   - Browser (V-4 client half): the fake closes `4403` while the person is mid-sentence (field focused, unsent text pending). The banner and the `readonly` field appear with no input; nothing more is sent on any socket (validated against a plant that resends the buffer).

2. **Purge before announce** (UX-DR30 rule 1, UX-DR31, `EXPERIENCE.md:233`; ledger `:706`, `:1305`; Q1, Q2).
   - On a `4403` the client, in this order and synchronously before any render: (1) stops dispatching inbound frames for that Space and discards every queued one (the generation guard); (2) clears both live regions (Presence and the Board/panel announcements, including `SyncNotice` and the editor status); (3) captures the retained text (AC3); (4) runs `ActiveSpaceState`'s purge, the one mechanism, so every registered holder (replica buffer, Presence, Board, task changes, offer state, lists) drops the Space; (5) only then renders the access-ended surface and focuses its banner.
   - A code comment states why, in the code's words: the reverse order renders a queued Presence or remote-edit frame one tick after "Access ended.", disclosing who was present in, and what was edited in, a Space the Account no longer belongs to.
   - Browser, validated against a plant: the fake sends a `presence` frame with another person and an `arrived` change, then `4403`, in one burst. No rendered state after the banner contains the person's name, the count or the arrived text, and no utterance after "Access ended." carries them. The plant (announce first, purge after) turns it red.
   - After the purge `TaskPresence` is not left unknown and `SyncStatus` is not left `Opening` under a dead socket (`:1305`; 7.6's `:1306` is sweep's).

3. **The person's own text stays, readonly, and is never sent** (FR-34, UX-DR30 rule 2, AD-9; V-5; `EXPERIENCE.md:168`, `:238`, `:526`; ledger `:1250`; Q1).
   - Before anything is detached, whatever the field holds unrecorded is recorded (`Record()` then JS `detach`), so the last keystrokes are kept, not dropped.
   - The retained text (Q1 (b): the person's own unsynchronised text) is shown in the access-ended surface in a `<textarea class="description-editor" readonly>` with the `revoked-edge` border and `text-muted` text (AC4). It is visible, focusable, selectable and copyable, and its value equals what the person typed and had not had admitted.
   - It is **not applied** and reaches the Space by **no route**: the buffer for that Space is purged (nothing drains), no `changes` frame is sent on any later socket, and nothing is resubmitted after a later sign-in or rejoin. Slices: the server already discards a frame on the ended lease and persists nothing (revocation Sync rows, `SyncOrdering`); a Slices case adds the composed path — a joined editor with a pending batch, a removal commits, the client's late resend on a new socket is refused at the upgrade (`404`) and the log holds no change after the commit.
   - When there is no unsynchronised text, the surface shows the banner alone, with no field and no "not saved" sentence.

4. **The revoked editor is `readonly`, never `inert` or `disabled`** (UX-DR10, DESIGN.md `:472-478`, `:496`; X-10; ledger `:24-28`; Q8).
   - The attribute is `readonly`. Neither `inert` nor `disabled` appears on the field or any ancestor. A code comment gives the reason: both remove the retained text from the accessibility tree and leave "selectable" true only by pointer.
   - CSS `description-editor-readonly`: `surface-page` ground, `text-muted` foreground, a hairline `revoked-edge` border (never `danger`), no transition or animation (DESIGN.md `:519`). `DesignFoundationGateTests` is extended to pin it (Trap T5).
   - Browser (X-10): the field is focusable by keyboard, its text can be selected and copied (`window.getSelection()` after select-all equals the text), the computed border colour is `revoked-edge` in both themes, and no `inert`/`disabled` is present.
   - Contrast: a new Architecture case asserts `revoked-edge` on `surface-page` and on `surface-card`, and `focus-ring` on `surface-page`, at ≥ 3:1 in both themes, with a planted-value oracle. `The_gated_set_is_exactly_the_eighteen_pairs_the_requirement_names` stays as it is (Q8).

5. **Demotion to Viewer: narrate, render the text, then the affordance is absent** (FR-34, FR-13, UX-DR30, UX-DR39; V-8; `EXPERIENCE.md:239`, `:399`, `:529`; ledger `:901`, `:908`, `:910`, `:1187`, `:1250`; Q2, Q11).
   - The server closes `4409`; the client reconnects at once, the `welcome` carries `viewer`, and `ActiveSpaceState.ReconcileAsync` narrates the drop. **The narration is rendered before the surface changes**, assertively, inside the open Task panel (Q2), and only then is the editor replaced by the description as rendered text, keeping its labelled region and its "Description" heading. The write affordances (description field, title field, pickers, delete) become absent, not disabled.
   - Focus goes to the rendered description region (programmatically focusable, `tabindex="-1"`), at the same scroll position. It never lands on `<body>` and never outside the `aria-modal` panel.
   - Read access continues uninterrupted: the Board, the panel, Presence and the List View stay; nothing is purged.
   - **Unsent text is not applied** (PRD FR-34 demotion clause): the session leaves its editing lease, pending changes are not sent, and any batch out that the server refuses is **not withdrawn silently** — the person's unsent text is shown beneath the rendered description as selectable text with "Your text below was not saved." (Q4). Closing the panel then lets it go (7.6's decision (b) pattern). This closes `:1187`.
   - Before the field leaves, the last keystrokes are recorded and the JS listeners detached (`:1250`).
   - **Ordering** (`:908`): a Role carried by a REST answer whose request started before the latest channel `welcome` was read never overrides the channel's Role (Q11). `RoleReconcileTests` gains the case.
   - **Bounded narration** (`:910`): `DropAsync` waits for the narration to render for at most a bounded time (Q11: 2 s), then applies the drop anyway; a request's answer is never held longer than that.
   - Browser: the fake closes `4409` and welcomes as Viewer while the field is focused with pending text; assert in order: narration, rendered text in the same labelled region, focus on the region, no field, the unsent text shown as not saved, and no `changes` sent after the `4409`. The existing REST-reread case (`A_Role_reread_lower_swaps_the_editor_for_the_text_in_place`) keeps passing, amended to the narration-first order.

6. **Removed while disconnected resolves to "Access ended."** (FR-34, UX-DR30, `EXPERIENCE.md:242`; ledger `:1290`; Q3).
   - **Dominant finding:** a browser `WebSocket` cannot read an HTTP status, so an upgrade refused at the Space boundary (`404`, the removal) looks to the client like any failed connection. Today the client would retry until the 5-minute window ran out and then show the **reconciliation failure**, which UX-DR30 forbids. 7.7 adds the minimum: when an upgrade fails before `welcome`, before the next attempt and before declaring Failed, the client makes **one** ordinary REST read of the active Space (the existing arrival read). A `404` resolves to the access-ended state (AC2, AC3); a `401` to the Session end (AC1); anything else continues the backoff as today (Q3).
   - The probe sends nothing new to the server, adds no route, and does not distinguish "removed" from "Space deleted" (both are "Access ended."; AD-3 keeps the `404` uniform and the client does not branch on its cause).
   - Frames are discarded rather than queued: nothing in the buffer is sent; the state never shows "Your changes are sent." or any sync-succeeded state first (`EXPERIENCE.md:242`, 7.6 Trap T1). The disconnected banner gives way to the access-ended surface.
   - **Session identity** (`:1290`): each buffered session records the Session identity it was filled under (`SessionState`), and a drain checks it and sends nothing on a mismatch, independent of the purge order.
   - Browser: drop the socket, type, remove (the fake refuses every upgrade and answers the Space read `404`), let the clock run; the result is the banner with the typed text readonly, never the "could not be sent" copy, never "sent", and no `changes` frame ever sent. Replaces `Access_ending_during_the_reconnect_resends_nothing_and_is_not_the_failure_state` (amended, recorded).

7. **What was admitted before the change is kept** (FR-34, AD-9; V-6).
   - Revocation stops future writes and rolls back none. Slices: changes admitted before the removal commit are still in the description after it, read by a remaining Member (the `SyncOrdering` admitted-then-revoked case already covers the server; add the read by a remaining Member if it is not asserted).

8. **The banner carries the event; focus and announcement** (UX-DR38, UX-DR39, X-7; `EXPERIENCE.md:398`; Q4).
   - The banner is a `role="alert"` element with `tabindex="-1"`, text "Access ended." and, when text was retained, "Your text below was not saved." It receives focus when it appears, persists until dismissed, stays in the reading order, and the retained field is the next stop after it.
   - It is announced assertively, once; never throttled and never coalesced (at most one per Account per Space). An assertive interrupt flushing queued polite announcements is accepted and not a bug.
   - Dismissing it (a "Dismiss" button) leaves the retained field on screen until the person navigates; the route away goes to a Space from a fresh switcher read, **never a remembered last Space** (UX-DR32). The context bar no longer shows the ended Space's name.
   - The copy owns the string; no Space, Project or Task name appears.

9. **A Task deleted while open** (FR-23, UX-DR39; V-12; `EXPERIENCE.md:271`, `:401`; Q6).
   - Every participant with the Task open is told, **editors and non-editors alike**: the Host sends `task-deleted { taskId }` to connections present on the Task as well as to its editing leases (no new frame; an AD-8 note).
   - The Board takes the Task off and closes its panel. The person's unsent description text, if any, is shown in a retained-text panel with "This Task was deleted. Your text below was not saved." (`TaskDeletedWhileEditing`), the text in a `readonly` field. The panel receives focus and is announced. It is **not dismissible by a stray keypress**: Esc and outside clicks do nothing; only its "Dismiss" button closes it. With no unsent text, a panel states "This Task was deleted." with the same dismissal.
   - On dismissal focus goes to the **column that held the Task** (`BoardColumn`'s existing focus request), never the adjacent card and never the deleted card.
   - A Board reread that no longer finds the open Task takes the same path instead of letting the panel vanish with `_openTaskId` set.
   - Browser: two pages on the hub; B deletes A's open Task while A has unsent text; A sees the panel, focus on it, Esc ignored, Dismiss → focus on the column. A Viewer with the Task open is told too.

10. **Small surfaces under a Role drop** (ledger `:834`, `:835`).
    - `MembershipRow`: a Role picker open when the viewer's Role drops so that no option remains is closed (focus to its row's trigger or the row), never an empty fieldset with Change/Cancel.
    - `SpaceHome`: the narration region renders only alongside the arrival's content, never empty above a refusal.

11. **Server ordering and robustness** (AD-9, AD-8, AD-10; ledger `:797`, `:832`, `:833`, `:853`, `:1211`, `:1214`, `:1221`, `:1226`; Q7, Q9).
    - **Space deletion** takes the Memberships lock Exclusive before it reads the Members, and the **Invitation accept** takes the Memberships lock before it inserts the Membership, in one stated order with `ProjectsPerSpace` and the Invitations lock (record it). A Slices case forces the overlap on `LCK_M_%`: a Member accepted concurrently is either refused or pushed `4403`; a ping-only socket never stays open.
    - **Account deletion** (Q7): the Account's connections are suspended (leases marked pending, frames wait, nothing admitted) before the first leave and ended `4401` **after** the erase commits; a refused or interrupted deletion re-decides them, so no tab is closed with a final code by a deletion that did not happen. Slices: the refused case leaves the sockets open and serving; the completed case closes them `4401` (`Sign_out_and_Account_deletion_end_every_connection_of_the_Account` keeps passing).
    - **Session expiry** ends an idle connection: each connection arms an in-memory deadline at its Session's expiry (`CancelAfter`, no database, AD-10) and closes `4401` when it fires. Slices: an idle socket under a short-lived Session closes `4401` with nothing sent.
    - **Presence after removal** (`:853`): entering or refreshing a presence row re-reads the Membership under the Memberships lock Shared; a refresh of a row that is gone is a no-op, never a `500` or a `4503`. A Slices case forces the race on `LCK_M_%`.
    - **After commit** (`:832`): AC-level proof as in the ledger table.
    - **Owner Membership inserts** (`:833`): Q9.
    - **Purge holders** (`:1226`): `ActiveSpaceState`'s remarks list every holder, including the replica buffer.
    - Stale comments that name 7.7 (`AcceptInvitationHandler.cs:18`, `IMembershipChanges.cs:35`, `MembershipChangePublisher.cs:19-20`, `SpaceContentStores.cs:55-56`, `ActiveSpaceState.cs:54`) are corrected in the code this story touches, without story ids.

12. **Records and test support.**
    - `FakeSyncHub` gains `Close(page, code, reason)`; `FakeYelloApi` gains a way to refuse every upgrade while answering the Space read `404` (or reuses `KeepSyncDown` plus a held Space read). Document them in `TESTING-CONVENTIONS.md` ("Access ending - added by story 7.7"), with the purge-order plant.
    - Additive dated notes in `ARCHITECTURE-SPINE.md`, "Note (2026-12-xx, story 7.7, additive)": **AD-8** (`task-deleted` also to present connections; the Session-expiry deadline); **AD-9** (the client's invalidation path: purge, then announce; the probe after a failed upgrade; Account deletion suspends then ends after commit; the lock order for Space deletion and accept); **AD-10** (the Session-expiry deadline is in memory).
    - The ledger lines in the carried-in table, plus any new deferrals with owners that are not done stories.
    - Comments follow `CLAUDE.md`: why, not what; no story, AC, requirement or ledger ids in code.

## Tasks / Subtasks

- [x] **T1. Client access-ended path** (AC1, AC2, AC3, AC8)
  - [x] A scoped, non-Space-scoped holder for the access-ended state (retained text only, no Space data), set from the `4403` close and from the AC6 probe; cleared on navigation or the next arrival.
  - [x] The ordered sequence: stop inbound dispatch and drop queued frames, clear the live regions, `Record()` and capture the person's unsynchronised text, `ActiveSpaceState` purge, then render and focus the banner. One mechanism; no second purge.
  - [x] `4401` on the channel → `SessionState.SessionEndedAsync()`.
  - [x] The access-ended surface: banner (`role="alert"`, `tabindex="-1"`, focused, Dismiss), the `readonly` retained field, the route to a fresh switcher read. Copy in `ClientCopy.resx` (Q4).
- [x] **T2. Readonly editor styling and gates** (AC4)
  - [x] `description-editor-readonly` in `components.css` with `revoked-edge`; extend `DesignFoundationGateTests`; the three-pair contrast case with its oracle.
- [x] **T3. Demotion** (AC5, AC10)
  - [x] Editor: an `OnParametersSet` (or equivalent) that records and detaches before `CanEdit` false removes the field; the session leaves its lease and stops sending; a refused batch on demotion keeps the text as "not saved".
  - [x] Narration inside the open panel, assertive, before the swap; focus to the rendered region; `DropAsync` bounded; REST-vs-channel Role ordering.
  - [x] `MembershipRow` empty picker; `SpaceHome` empty narration region.
- [x] **T4. Removed while disconnected** (AC6)
  - [x] The one REST probe after a pre-welcome failure; `404` → access ended, `401` → Session end.
  - [x] Session identity recorded on buffered sessions and checked before a drain.
- [x] **T5. Task deleted while open** (AC9)
  - [x] Host: `EndTask` also tells connections present on the Task.
  - [x] Client: Board-level handling of `task-deleted` for the open Task (remove the card, close the panel), the retained-text panel (focus, announce, Esc ignored, Dismiss), focus to the column; the reread path.
- [x] **T6. Server robustness** (AC11)
  - [x] Memberships lock in Space deletion and in the accept (stated order); Account deletion suspend/end-after-commit; the Session-expiry deadline; presence under the Memberships lock and a no-op refresh; Q9's Owner-insert publishes; the after-commit proof; remarks and stale comments.
- [x] **T7. Tests**
  - [x] Slices: composed unsent-text case (AC3); admitted-before retained read by a remaining Member (AC7); Space deletion vs accept on `LCK_M_%`; Account deletion refused and completed; Session-expiry idle close; presence race on `LCK_M_%`; after-commit subscriber with plant; Owner-insert publishes (Q9); `task-deleted` to a present Viewer connection.
  - [x] Architecture: the three contrast pairs (oracle); the readonly CSS gate; a gate that no `inert`/`disabled` is applied to the description field (source scan of the editor and surface components); `ActiveSpaceState` purge holders (the existing gates stay green).
  - [x] Client (Playwright, `page.Clock`, no sleeping): removal mid-edit (V-4/V-5 client half); purge-before-announce with the plant; readonly/selectable/copyable/border (X-10); banner focus, reading order, one assertive utterance (X-7); `4401` → sign-in; demotion via `4409` (V-8 client half) with unsent text; removed while disconnected; Task deleted while open (editor and Viewer), Esc ignored, focus to column; Role picker; Space home narration; amended `Access_ending_during_the_reconnect…` and `A_Role_reread_lower…`.
  - [x] Revocation and Isolation suites whole, unchanged rows green. No row added unless a new route appears (none is expected).
- [x] **T8. Docs and ledger** (AC12).
- [x] **T9. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Architecture whole. Revocation whole. Isolation whole. Slices filtered to `*Sync*`, `*ActiveSpaceEndpointTests*`, `*SyncLeaseRegistryTests*`, `*SpacePresence*`, `*DeleteAccount*`. Client filtered to `*DescriptionEditorTests*`, `*RoleDropTests*`, `*TaskDetailTests*`, `*MembershipSection*`, the Board/column focus classes and `*SpaceHome*`/arrival classes.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`), in the background, logged to `artifacts/test-runs/7-7-access-ends-while-the-door-is-still-open-develop.log`.

### Review Findings

Code review 2026-12-12 (Blind Hunter, Edge Case Hunter, Acceptance Auditor over `3769c8f..HEAD`): 49 raw findings, 33 after deduplication; 9 patched, 15 deferred as low, 0 deferred otherwise, 0 decisions, 9 dismissed.

- [x] [Review][Patch] The deleting tab showed "This Task was deleted." for its own deletion when the `task-deleted` frame (now sent to present connections) overtook the DELETE's `204`, and then lost its focus move to the column [Yello.Client/Components/BoardView.Gone.cs:18] — `OnTaskDeleted` now ignores the frame while `_deleting` is that Task.
- [x] [Review][Patch] A demotion after a refused batch relabelled `Unsent` (the whole field, other people's admitted text included) as the person's own "not saved" text, and a later `4403` then carried it into the access-ended surface after the purge [Yello.Client/Components/DescriptionSession.cs:294,313] — `Unsaved()` never returns `Unsent`; `Demote` takes `NotSaved` only from the person's own split and otherwise leaves the 7.6 not-sent failure as it was.
- [x] [Review][Patch] A Board re-read that no longer found the open Task requested column focus in the same pass that showed the deleted-Task statement, so focus left the statement before Dismiss [Yello.Client/Components/BoardView.Paging.cs:310] — `KeepFocusIdentity` is skipped when the statement is shown.
- [x] [Review][Patch] Dismissing the access-ended banner removed the focused Dismiss button and left focus on `<body>` [Yello.Client/Components/AccessEndedSurface.razor:66] — focus moves to the kept field, or to the emptied banner when nothing was kept; the browser case asserts it.
- [x] [Review][Patch] The Dismiss button sat inside the `role="alert"` banner, so Tab from the banner reached Dismiss before the kept field and the alert's text included "Dismiss" [Yello.Client/Components/AccessEndedSurface.razor:24-49] — the button follows the field, outside the alert; the browser case asserts Tab from the banner lands on the field.
- [x] [Review][Patch] `The_Invitation_accept_queues_on_the_Memberships_lock_ahead_of_a_Space_deletion` proved the lock wait but not that the deletion read the accepted Member [tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.AccessEnded.cs:279] — it now asserts the joiner is published twice (accept and deletion) when the accept answered `200`, none otherwise.
- [x] [Review][Patch] `TESTING-CONVENTIONS.md` named "announcing before `Purge`" as the purge-order plant, the very plant the Debug Log records as staying green [tests/TESTING-CONVENTIONS.md:1073] — it now names the one-macrotask deferral that turns the case red, and says why the same-turn swap is not a valid plant.
- [x] [Review][Patch] AC1's resend plant had never been run [tests/Yello.Tests.Client/DescriptionEditorTests.AccessEnded.cs:86] — run at review: `AccessEnding` keeping the Space and `SyncReconnect` going on after a final close turned `Removal_mid_sentence…` red on "no further `changes` frame" (1 expected, 2 sent); restored from saved content in a `finally` (`artifacts/test-runs/7-7-review-plant-resend.log`; the first plant build was refused by S3776/S1541).
- [x] [Review][Patch] Comments the diff added or changed carried ids or narrative: "(Lee's Q3 (a))", "Story 4.4 … (AC6, Q7 (a))", "FR-33", "AC11 race 3", "the server half is 7.3's", "regression gate for V-6", "UX-DR7", "Q4's recommended wording … record it in the Debug Log", stale "Locator assumptions (correct here first …)", and two XML docs that restated the member [AcceptInvitationHandler.cs:17, SpaceContentStores.cs:54, ActiveSpaceState.cs:62, ChangeMembershipRoleRace.cs:174, ActiveSpaceEndpointTests.AccessEnded.cs:52,97, ColorTokenContrastTests.UsedPairs.cs:10, DescriptionEditorTests.AccessEnded.cs:16, .Demotion.cs:22, .TaskDeletedWhileOpen.cs:20, TaskDeletedEventArgs.cs:10, SyncEndedEventArgs.cs:10].
- [x] [Review][Defer] The Session-expiry deadline capped at 40 days ends a still-valid connection `4401` at the cap instead of leaving it to the per-frame check [Yello.Host/Sync/SyncSessionExpiry.cs:34] — deferred, low severity
- [x] [Review][Defer] The presence insert's `REPEATABLEREAD` hold on the Membership row, taken at the boundary before the endpoint's application locks, can deadlock with a removal or a Space deletion; a victim whose Membership still stands is answered `500` [Yello.Infrastructure/Persistence/SpacePresenceRegister.cs:191] — deferred, low severity
- [x] [Review][Defer] Account-deletion suspension gaps: a connection opened during the deletion is not held (its leaves close it `4403`); `MarkPending` runs outside the guard; overlapping suspensions of one Account; an erase that commits and then throws resumes the leases [Yello.Host/Sync/SyncLeaseRegistry.Suspension.cs:17] — deferred, low severity
- [x] [Review][Defer] A batch in flight when `4403` or demotion lands is counted as the person's unsaved text, though the server may have admitted it [Yello.Client/Components/DescriptionSession.cs:313] — deferred, low severity
- [x] [Review][Defer] `DescriptionUnsaved.Split` stops at the first withdrawal that fails, so earlier own changes count as admitted [Yello.Client/Components/DescriptionUnsaved.cs:45] — deferred, low severity
- [x] [Review][Defer] A welcome from a superseded attempt, or for another Space, still reconciles and stamps `_welcomedAt`, so fresher REST answers can be dropped as older [Yello.Client/Sync/SyncConnection.cs:410, Yello.Client/Spaces/ActiveSpaceState.cs:287] — deferred, low severity
- [x] [Review][Defer] The welcome's reconcile is now awaited inside the attempt: an exception from a `RoleDropping` subscriber ends the reconnect loop silently with the socket open [Yello.Client/Sync/SyncConnection.cs:410] — deferred, low severity
- [x] [Review][Defer] A second open Task deleted while a deleted-Task statement is up replaces the first statement's kept text, and the reused component does not take focus again [Yello.Client/Components/BoardView.Gone.cs:58] — deferred, low severity
- [x] [Review][Defer] A drop narrated by the panel's narration keeps `Speaker` on it after the panel closes, so the layout narration never shows a surviving sentence [Yello.Client/Components/RoleNarration.razor:125] — deferred, low severity
- [x] [Review][Defer] `MembershipRow._orRow` can stay true after a cancel, so a later empty re-read leaves the picker open with nothing rendered [Yello.Client/Components/MembershipRow.razor:292] — deferred, low severity
- [x] [Review][Defer] Two stray double blank lines left in production code [Yello.Client/Sync/SyncConnection.cs:43, Yello.Host/Sync/SyncConnection.cs:204] — deferred, low severity
- [x] [Review][Defer] The deleted-Task statement is a `role="alert"` inserted already holding its text (focus carries it), and the alert wraps its field and Dismiss [Yello.Client/Components/TaskGoneNotice.razor:10] — deferred, low severity
- [x] [Review][Defer] The demoted region's heading is focused without `preventScroll`; no case checks the scroll position [Yello.Client/Components/DescriptionEditor.razor.cs:251] — deferred, low severity
- [x] [Review][Defer] `A_drop_whose_narration_never_renders_is_applied_after_the_bound` waits about 2 s of real time and passes for any bound under its 10 s timeout [tests/Yello.Tests.Architecture/RoleReconcileTests.cs:228] — deferred, low severity
- [x] [Review][Defer] The story's "ATDD artifacts" table still lists the scaffolds as skipped [this file, "ATDD artifacts"] — deferred, low severity

Dismissed (9): the probe reading any `404` as access ended (by design, AD-3 keeps the `404` uniform); Q14 decided (b) (permitted, ledgered); the AC3 Slices case not attempting a resend (the refused upgrade leaves no socket to resend on); the idle-tab gate now giving the tab a channel (Q3 (a)); AC2's live-region clearing inside the purge (one synchronous turn); the after-commit plant going red by an indirect route (it goes red); `ForbiddenSignalSelector` matching only non-empty alerts (an empty alert says nothing); the presence row hold instead of the Memberships lock (a recorded deviation with its reason; its deadlock risk is deferred above); an empty retained string in the deleted-Task statement (removed by the `Unsaved()` patch).

## Dev Notes

### The shape of the story in one paragraph

The server half of FR-34 is already built and proven: since 7.3 a removal invalidates the lease after the commit, the connection closes `4403`, a frame on the ended lease is discarded unpersisted, and the description append re-reads the author under the Memberships lock, so unsynchronised text cannot reach the Space (revocation Sync rows, `SyncOrdering` V-9). What is missing is everything the **person** sees. Today a `4403` only sets `SyncStatus.Ended`: nothing is purged, nothing is announced, the field is removed rather than made `readonly`, and the last keystrokes are dropped. 7.7 builds the client's invalidation path (purge, then announce), the access-ended surface with its focused banner and the retained text, the demotion path, the removed-while-disconnected resolution, and the Task-deleted-while-open panel; and closes the server-side ordering gaps the ledger handed it.

### Dominant finding: a disconnected client cannot hear "access ended"

AC6. The upgrade is an ordinary Space-scoped request, so a removed Member's reconnect is refused at the boundary with a `404` **before** the socket is accepted. A browser `WebSocket` exposes no HTTP status, so the client sees an ordinary failed connection and would retry until the window ends, then show "Your changes could not be sent." — the exact reconciliation failure UX-DR30 forbids. Closing a socket with `4403` after accepting a non-Member's upgrade is not an option: it would answer a non-Member differently from a never-Member and create an AD-3 oracle. Q3 (a) adds one REST read of the Space after a pre-welcome failure; its `404` is the uniform boundary answer, already permitted, and needs no new route.

### Second finding: the purge would destroy the very text the AC keeps

AC2/AC3. The editor lives in `BoardView`, keyed by Space and purged with it, and the replica buffer is purged too. Purging first (as UX-DR30 demands) would take the person's text with it. So the text is captured as step (3), before step (4), into a holder that is **not** Space-scoped and holds only the person's own typing. Which text counts as "their own" is Q1.

### Contradictions found (recorded; resolve only as stated)

- **C1. "The editor becomes `readonly`" vs "everything that came from the Space goes"** (`EXPERIENCE.md:238` vs `:168`, `:235`). The description field holds other people's text too. Resolved by Q1.
- **C2. Demotion: "unsynchronised changes are not applied" (PRD) vs "the User's own text stays"**. Both hold: not sent, shown as not saved. AC5.
- **C3. "Within 1 second"** is in this story's AC and in 7.8's. 7.7 builds a path with no added delay and asserts the effect without user action; 7.8 measures the second (V-4's timing, SM-2).
- **C4. `test-design-qa.md:283` says "editor inert"**; DESIGN.md and the epic say `readonly`, never `inert`. The spine wins (DESIGN.md `:478`); V-4's word is read as "ended".
- **C5. Task deleted: "the panel closes to the Board" and "retained in a panel that receives focus"** (`EXPERIENCE.md:271`). Resolved in AC9: the Task panel closes; a separate retained-text panel opens over the Board.
- **C6. The FR-34 banner is `role="alert"` and the Role narration is `role="status|alert"` in the layout**, outside the `aria-modal` panel. Resolved by Q2.

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in the Completion Notes and the Change Log. None needs Lee before work starts; Q12 hands an entry to Lee and Q8/Q10 hand entries to UX.

1. **What text is retained on removal** (AC3; C1).
   - (a) The whole field as it was on screen, readonly. Cost: the description includes other people's writing, which "came from the Space"; it stays in memory and on screen after the purge.
   - **(b) Recommended:** only the person's own unsynchronised text — the inserts of their pending and in-flight changes, in document order, joined with line breaks. Holds "the Space's data goes" literally, is exactly what "not saved" refers to, and is what the user would copy. With none, the banner alone.
   - (c) Nothing. Cost: forbidden ("wiping it would be gratuitous").
2. **Where the demotion narration is spoken** (AC5; C6).
   - **(a) Recommended:** while the Task panel is open, the drop's narration renders in an assertive region inside the panel's description area (the panel is `aria-modal`, so content outside it may not be exposed); the layout's narration is suppressed for that drop. Otherwise the layout's narration as today.
   - (b) Keep the layout narration. Cost: focus and the utterance land outside the modal.
3. **How a disconnected client learns it was removed** (AC6; dominant finding).
   - **(a) Recommended:** one REST read of the active Space after each upgrade that fails before `welcome` (rate-limited by the existing backoff); `404` → access ended, `401` → Session end.
   - (b) Accept the upgrade and close `4403`. Cost: an AD-3 oracle (a non-Member and a never-Member would differ).
   - (c) Leave it to the window's end. Cost: shows the reconciliation failure, forbidden by UX-DR30.
4. **Copy** (AC2, AC5, AC8, AC9). Fixed: "Access ended." Recommended for the rest (terse, no apology, `EXPERIENCE.md:99-103`): "Your text below was not saved." (removal and demotion, only when text is retained); "Dismiss"; the Task-deleted panel keeps `TaskDeletedWhileEditing` and adds "This Task was deleted." for the no-text case. Record changes in the Completion Notes.
5. **`4401` on the channel** (AC1).
   - **(a) Recommended:** route through `SessionState.SessionEndedAsync()`, identical to a REST `401` (purge, sign-in with the reason). Unsent text is not restored after re-authentication (7.6's C2; UX-DR35).
   - (b) Show the access-ended surface with the text. Cost: two different answers to one event depending on the surface that heard it first.
6. **Who is told of a Task deletion** (AC9; V-12).
   - **(a) Recommended:** `EndTask` also sends `task-deleted` to connections present on the Task (Viewers and editors who have not joined); additive under `yello.sync.v1`, with an AD-8 note.
   - (b) Rely on `tasks-changed` and a reread. Cost: a non-editor's open panel is told nothing until Refresh, a silent drop V-12 forbids.
7. **Account deletion's order** (AC11; `:1211`).
   - **(a) Recommended:** suspend the Account's leases (pending) before the first leave, end them `4401` after the erase commits, re-decide them on a refusal or an interruption. The leaves' own `MembershipChanged` publishes find the leases already pending and must not end them `4403` first (state how, for example the registry's suspension wins over a decision).
   - (b) End after commit with no suspension. Cost: each leave closes `4403` first, then the Account end has nothing to close; the tab shows "Access ended." instead of the Session end.
8. **The contrast pairs** (AC4; `:24-28`).
   - **(a) Recommended:** a second, separately named Architecture case asserts the three used pairs at ≥ 3:1 in both themes; the 18-pair gate and its count stay; re-own the UX-DR7 table amendment to **UX**.
   - (b) Add them to the 18. Cost: a UX-DR7 amendment a developer may not make.
9. **Owner Membership inserts at Space creation and registration** (AC11; `:833`).
   - **(a) Recommended:** record `MembershipChanged` and wire commit hooks into `SpaceCreationScope` and `AccountRegistrationStore`'s unit of work, so AD-9 ("any operation mutating a Membership") holds literally; no subscriber acts (no lease can exist) and the log line is the evidence.
   - (b) Close as accepted with an AD-9 note that a Membership created with its Space publishes nothing because no lease can exist. Cost: a rule with an exception, for no runtime gain either way.
10. **Text in create and rename fields on a Role drop** (`:902`).
   - **(a) Recommended:** re-own to **UX**. FR-34 and UX-DR30 govern the description editing session; titles and names are single-line forms whose loss on a drop is minor, and keeping them needs a UX decision on where they are shown once the affordance is absent.
   - (b) Keep the Task panel title draft as "not saved" text like the description. Cost: a second retained-text surface in the panel.
11. **Role ordering and the narration bound** (AC5; `:908`, `:910`).
   - **(a) Recommended:** the client stamps when each REST request started and when the last `welcome` Role was applied; a REST Role from a request started earlier is ignored. `DropAsync` waits at most **2 s** for the narration to render.
   - (b) A server sequence number on the `Yello-Role` header. Cost: a contract change to every response.
12. **The Offer indicator pushed live** (`:960`).
   - **(a) Recommended:** re-own to **Lee**: an Ownership Offer is not a Membership change, so pushing it needs a new outbound frame and is a product decision outside FR-34.
   - (b) Add an `offer-changed` frame here. Cost: scope beyond the story's requirements.
13. **Buffered text of other Tasks on removal** (AC3).
   - **(a) Recommended:** only the open panel's text is retained; sessions buffered for closed panels are discarded with the purge (nothing on screen shows them, and they cannot be sent).
   - (b) Retain all of them in the surface. Cost: text from Tasks not on screen, with no title to say which (the title is Space data).
14. **A REST boundary `404` on the active Space** (UX-DR31).
   - **(a) Recommended:** `SpaceArrival.Refuse` for the active Space also runs `ActiveSpaceState`'s purge before rendering "Not available.", so a removal learned on the request path leaves nothing in memory either. The surface stays "Not available." (no branch on cause, UX-DR32).
   - (b) Leave it. Cost: the socket, buffer and Presence stay in memory until navigation.

### Architecture compliance (must)

- **AD-8**: no frame on an ended lease is applied, persisted or relayed; the client never resends the buffer after a `4403`. `task-deleted` to present connections goes through the registry, not a second path.
- **AD-9**: invalidation stays push-driven; no timer, no poll. The AC6 probe is triggered by a failed upgrade, never by a timer of its own.
- **AD-10**: the Session-expiry deadline is in memory (`CancelAfter`). `No_production_code_runs_on_a_timer_or_as_a_hosted_service` and `No_client_file_polls_on_an_interval` stay green.
- **AD-3 / UX-DR32**: the boundary `404` is unchanged; the client does not branch on why the probe was refused.
- **UX-DR31 / AD-7**: one purge mechanism; nothing Space-scoped survives it except the person's own text in a non-Space-scoped holder; nothing in browser storage (`ClientStorageBanTests`).
- **UX-DR38**: assertive for permission changes; no Space name; per-tab.
- **NFR-6 / I-17**: logs carry ids and codes, never text, titles or names.
- **No new NuGet package and no new project.** No EF migration expected. Stop and record it if one becomes necessary.

### Traps

- **T1. Record before detach.** Every path that removes or freezes the field (close, `CanEdit` false, Task deleted, purge) calls `Record()` first, then JS `detach`. The JS module records after rAF or 100 ms, so keystrokes in flight are otherwise lost.
- **T2. Capture before purge.** The `DescriptionBuffer` purge discards sessions; capture the retained text first.
- **T3. One purge.** Do not add a parallel "access ended" purge. Call `ActiveSpaceState`'s purge; register anything new with it.
- **T4. No sync-succeeded state first.** "Your changes are sent." must never show before a `4403` or a probe `404` (7.6 T1).
- **T5. The design gate.** `SelectsComponent` matches any selector containing `.description-editor` and pins the hairline border colour; a `.description-editor[readonly]` rule with `revoked-edge` will trip it. Amend the gate deliberately for the readonly variant (recorded), do not weaken it.
- **T6. No motion.** Nothing in the description region transitions (`DescriptionMotion` gate); revocation lands at once (DESIGN.md `:519`).
- **T7. Playwright routed sockets.** Close through the fake (`CloseSync`, the new hub `Close`), never by navigation. Install `page.Clock` before load.
- **T8. Planted violations** are restored from saved content in a `finally`, never with `git checkout`, `git restore` or `git reset`.
- **T9. Races are forced** on `LCK_M_%` or the Memberships lock; timing cases go in a `DisableParallelization` collection; never `Task.Delay` to synchronise.
- **T10. Leftover `Yello.Host.exe`** locks the build (`Get-Process Yello.Host`).
- **T11. S1200 coupling.** Expect partial classes and small new types rather than growing `SyncConnection`, `DescriptionSession`, `DescriptionEditor` or `BoardView`.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| Removal mid-edit: readonly + banner, nothing sent | Client | E2E | P0 | FR-34, V-4, V-5, NFR-2 |
| Purge before announce (plant) | Client | E2E | P0 | UX-DR30, UX-DR31, FR-34 |
| Unsent text never reaches the Space (composed) | Slices | INT | P0 | FR-34, V-5, V-7, AD-9 |
| Admitted-before retained | Slices | INT | P0 | FR-34, V-6 |
| Demotion: narrate, render, absent; unsent not applied | Client | E2E | P0 | FR-34, V-8, UX-DR39 |
| Removed while disconnected → "Access ended." | Client | E2E | P0 | FR-34, UX-DR30 |
| Readonly, selectable, border (X-10); contrast pairs | Client, Architecture | E2E, ARCH | P1 | UX-DR10, X-10, NFR-9 |
| Banner focus, reading order, one assertive utterance | Client | E2E | P1 | X-7, UX-DR38, UX-DR39 |
| Task deleted while open (editor and Viewer), column focus | Client, Slices | E2E, INT | P1 | FR-23, V-12, UX-DR39 |
| Space deletion vs accept; Account deletion order; Session expiry | Slices | INT | P1 | V-11, AD-9, AD-8 |
| Presence race; after-commit proof; Owner-insert publishes | Slices | INT | P2 | AD-9 |
| Role picker, Space home region, Role ordering, bounded narration | Client, Architecture | E2E, UNIT | P2 | FR-13, UX-DR38 |

- **ATDD:** build, then confirm the new scaffolds are discovered with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Architecture, Revocation and Isolation whole; then one full run without the browser suite, in the background.
- **Review:** one final full run including the browser suite.
- Reuse `MigratedDatabaseFixture`, `HostPool`, the revocation and isolation worlds, `ClientSurfaceFixture`, `FakeSyncHub`, `FakeYelloApi` and `SyncWire`. Add no container-backed fixture.

### Previous story intelligence (7.6, 7.5, 7.4, 7.3)

- 7.6 built `SyncStatus` (`Ended` on 4403/4401), `DescriptionBuffer` (purged with the Space and the Session), the rejoin, and the "text kept as a `<p>`" failure pattern. 7.6 deliberately left `4403` on the path 7.7 builds and kept it off the reconciliation failure (`Access_ending_during_the_reconnect…`).
- 7.6's review decision (b): a failure that cannot be retried is let go when the panel that showed it closes. Reuse it for demotion's "not saved" text.
- 7.6's review: the Role is reconciled from every `welcome`. AC5 rides it.
- 7.5's review: an ended lease never re-enters Presence (`SyncLease.HasEnded`).
- 7.4: `task-deleted` is a frame, not a close; the deleted state keeps the text as `<p>`.
- 7.3: the ordering seam on the Memberships lock; `BurnIn 100x` on the three ordering cases.
- Browser classes the filtered runs skipped have caught regressions at review twice (7.3, 7.6: `TouchDragTests`). Include the Board and arrival classes.

### Git intelligence

- `e0ee44f` (7.6 review): batch settled once; refused resend leaves the lease; Role reconciled from every welcome; `DescriptionBuffer.Drop`.
- `c54989b` (7.6 dev): `SyncStatus`, `DescriptionBuffer`, `SyncNotice`, `tasks-changed`, rejoin with identity.
- `d07d36c`, `8f80fa8` (7.5): Presence, `SyncLease.HasEnded`, `Resnapshot`.

### Latest technical specifics

- No version changes (.NET 10.0.11, Playwright 1.62.0).
- A browser `WebSocket` exposes neither the HTTP status of a refused upgrade nor a reason; the close event shows `1006`. This is why AC6 needs the REST probe.
- `readonly` on a `<textarea>` keeps it focusable, selectable and in the accessibility tree; `inert` and `disabled` do not (HTML spec; DESIGN.md `:478`).
- An assertive live region interrupts queued polite announcements; a `role="alert"` element inserted and focused is the reliable carrier (`EXPERIENCE.md:398`).

### Project Structure Notes

- **New (expected):** a client access-ended holder and surface (for example `Yello.Client/Spaces/AccessEnded.cs`, `Components/AccessEndedSurface.razor`); a retained-text panel for Task deletion (for example `Components/TaskDeletedPanel.razor`); test partials (`DescriptionEditorTests.AccessEnded.cs`, `.Demotion.cs`, `.TaskDeletedWhileOpen.cs`; Slices `ActiveSpaceEndpointTests.AccessEnded.cs`; an Architecture contrast case).
- **Changed:** client `SyncConnection.cs`, `SyncSockets.cs`, `SyncReconnect.cs`, `SyncStatus.cs`, `SyncInbound.cs`, `TaskPresence.cs`, `DescriptionEditor.razor(.cs)`, `DescriptionSession.cs`, `DescriptionBuffer.cs`, `description-editor.js`, `ActiveSpaceState.cs`, `RoleNarration.razor`, `YelloApiHandler.cs`, `TaskDetail.razor`, `BoardView.razor(.cs)`, `MembershipRow.razor`, `SpaceHome.razor`, `SpaceArrival.razor`, `MainLayout.razor`, `ClientCopy.resx`, `components.css`; Host `SyncLeaseRegistry.cs`, `SyncConnection.cs`; Application `DeleteAccountHandler.cs`; Infrastructure `SpaceStore.cs`, `InvitationStore.cs`, `SpacePresenceRegister.cs`, `SpaceCreationScope.cs`, `AccountRegistrationStore.cs`; tests and fakes; `ARCHITECTURE-SPINE.md`, `TESTING-CONVENTIONS.md`, `deferred-work.md`.
- **Variance:** none expected. Stop and record it if a migration, a new frame beyond Q6's reuse, or a new package becomes necessary.

### References

- `_bmad-output/planning-artifacts/epics.md:137`, `:155`, `:172`, `:248`, `:274-283`, `:327`, `:2388-2392`, `:2659-2712` (story), `:2714-2749` (7.8)
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:301`, `:310`, `:579-590`, `:698`, `:855`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:92-99`, `:132-167`, `:183-190`, `:396-415`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md:99-109`, `:158-168`, `:227-244`, `:271`, `:380-405`, `:518-529`; `DESIGN.md:25`, `:40`, `:245-256`, `:323`, `:337`, `:472-482`, `:496`, `:501`, `:519`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:269-271`, `:492-493`, `:513`, `:1039`, `:1113`
- `_bmad-output/specs/spec-yello/acceptance-criteria.md:341`
- `_bmad-output/test-artifacts/test-design-qa.md:116-118`, `:164`, `:205`, `:259-289`, `:351-352`, `:357`, `:368`; `test-design-architecture.md:206`, `:310`, `:404-420`
- `tests/TESTING-CONVENTIONS.md:792-830`, `:964-1058`
- `_bmad-output/implementation-artifacts/7-6-reconcile-after-a-disconnection.md`, `7-5-see-who-else-is-here.md`, `7-4-edit-a-description-at-the-same-time-as-someone-else.md`, `7-3-the-sync-channel-that-carries-no-authority.md`, `4-7-a-viewers-space-and-a-role-that-drops-beneath-you.md`
- `_bmad-output/implementation-artifacts/deferred-work.md:24-28`, `:706-707`, `:721-722`, `:797`, `:832-835`, `:853`, `:901-902`, `:908`, `:910`, `:960`, `:1187`, `:1211`, `:1214`, `:1221`, `:1226`, `:1250`, `:1290`, `:1305`

### ATDD artifacts - red-phase scaffolds already in the tree

Checklist: `_bmad-output/test-artifacts/atdd-checklist-7-7-access-ends-while-the-door-is-still-open.md`. It also lists the
stand-ins to confirm (copy constants, locators, the in-panel narration carrier), what was not scaffolded and why (AC10, the
presence race, the after-commit proof, the buffer's Session identity), and the existing tests the implementation will turn
red (`Access_ending_during_the_reconnect…`, `A_Role_reread_lower…`, `A_deleted_Task_is_stated_in_the_region…`).

| Scaffold file | Cases | ACs | Green today |
|---|---|---|---|
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.AccessEnded.cs` | 7 (5 skipped) | AC3, AC7, AC9, AC11 | `Unsent_text_held_across_a_removal…`, `Changes_admitted_before_the_removal…` |
| `tests/Yello.Tests.Architecture/DesignFoundationGateTests.DescriptionEditorReadonly.cs` | 3-row theory + 1 (skipped) | AC4 | none |
| `tests/Yello.Tests.Architecture/AccessEndedClientGateTests.cs` | 3 (1 skipped) | AC4 | `No_description_field_is_inert_or_disabled`, the matcher oracle |
| `tests/Yello.Tests.Architecture/ColorTokenContrastTests.UsedPairs.cs` (class made partial) | 2 | AC4 (Q8) | both (the three used pairs and their oracle) |
| `tests/Yello.Tests.Architecture/RoleReconcileTests.cs` | +1 (skipped) | AC5 (bounded narration) | none |
| `tests/Yello.Tests.Client/DescriptionEditorTests.AccessEnded.cs` | 7 (skipped) | AC1, AC2, AC3, AC4, AC6, AC8 | none |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Demotion.cs` | 2 (skipped) | AC5 | none |
| `tests/Yello.Tests.Client/DescriptionEditorTests.TaskDeletedWhileOpen.cs` | 3 (skipped) | AC9 | none |

Fakes (AC12, additive): `FakeSyncHub.Close(page, code, reason)` (queued behind frames already sent) and
`FakeYelloApi.SendTaskDeletedToThePresent(taskId)`. Removed-while-disconnected reuses `KeepSyncDown` plus
`ArrivalRefusals[space] = 404`.

Activation order, riskiest assumption first:
1. Client `A_burst_ending_in_4403_discloses_nothing_of_the_Space_after_the_banner` (capture before the one purge, purge
   before announce), with the announce-first plant turning it red once.
2. Client `Removal_mid_sentence…`, `Access_ending_with_nothing_unsent…`, `A_session_ended_close_lands_on_sign_in…`.
3. Architecture `A_component_renders_the_description_field_readonly` and the readonly CSS gates; Client
   `The_revoked_field_is_readonly…`, `The_banner_is_focused…`.
4. Client `Removed_while_disconnected_resolves_to_access_ended…` (the probe).
5. Architecture `A_drop_whose_narration_never_renders…`; Client `A_demotion_on_the_channel…`, `A_REST_Role_from_a_request_older…`.
6. Slices `A_Task_deletion_tells_a_present_connection_that_never_joined`; the three Client Task-deleted cases.
7. Slices AC11: the part-way Account-deletion refusal, the accept lock, the Session expiry, Q9's publishes.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and
the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (claude-opus-5-5), bmad-dev-story, unattended develop phase.

### Debug Log References

- Order of work: the server half (AC11) and most of the client path were written before the scaffolds were activated, so red-green for those scaffolds was confirmed by plants rather than by a pre-implementation run. Slices plants (`artifacts/test-runs/7-7-dev-plant-slices.log`): `hooks.Committed()` moved before `CommitAsync` in `MembershipActiveSpaceResolver` turned `A_Membership_change_is_delivered_only_once_its_commit_is_visible_to_another_connection` red; a presence insert that ignores the Membership check turned `A_request_past_the_boundary_puts_no_presence_back_for_a_Member_removed_under_it` red. Both restored in a `finally`.
- Purge-order plant (`artifacts/test-runs/7-7-dev-plant-client*.log`): announcing before `Purge` in the same synchronous turn stays green (logs 1, 2), because the page's `MutationObserver` only sees the state at the end of the JS task and Blazor renders the whole handler at once; the order that matters is that no render shows the banner while Space content is still there. The plant that defers the purge one macrotask past the banner turns `A_burst_ending_in_4403_discloses_nothing_of_the_Space_after_the_banner` red (log 5). Logs 3 and 4 are plant builds the analyzers refused (S109, S8949). Restored in a `finally` each time.
- Deviation from T6's "presence under the Memberships lock": the presence insert reads the caller's Membership row `REPEATABLEREAD` and holds it to the commit instead. The boundary runs before every endpoint's own locks, so taking the Memberships application lock there inverts the stated lock order (Invitations or Projects-per-Space first, then Memberships). The refresh became one guarded `ExecuteUpdate`, so a row a removal or cascade took meanwhile is updated nowhere.
- Scaffold corrections:
  - `A_REST_Role_from_a_request_older_than_the_channels_welcome_never_overrides_it`: it held the Board read (`/board`), but a same-Space re-arrival reads the active Space, not the Board; it now holds `/{spaceId}`. It also flipped the fake's Role back to Member to make the held answer stale, which made the reconnect's own later reads carry Member legitimately; the fake gained `ReleaseSpaceReadCarrying(role)`, which gives only the held answer the older Role.
  - `A_Board_reread_that_no_longer_finds_the_open_Task_states_the_deletion`: `Blazor.navigateTo` to the same Board does not reread it (a same-route navigation keeps the page). The reread is now the one a move refused `409 task-position-unavailable` makes, with the Task deleted while the move was out, and focus goes to the column the Task was last shown in (Doing, where the move had placed it).
  - `DemotionEntry` (Demotion scaffold): Playwright cannot construct a positional record from `EvaluateAsync<T>`; the log is read through `JSON.stringify` and `System.Text.Json`.
- Existing tests amended for the new behaviour: `Access_ending_during_the_reconnect_resends_nothing_and_is_not_the_failure_state` (the text now shows in the access-ended surface's readonly field); `A_deleted_Task_is_stated_in_the_region_and_the_unsent_text_is_kept` (the panel closes and the Board's deleted-Task notice keeps the text); `A_Role_reread_lower_swaps_the_editor_for_the_text_in_place` (now also asserts the narration renders before the field leaves); `RoleDropTests.Focus_in_a_removed_control_moves_to_the_narration_and_never_to_the_body` (the narration is the panel's own while the modal panel is open); `RoleDropTests.An_idle_tab_sends_no_request` (the tab now has its channel open, as in the app: without one, each failed attempt makes the probe read).
- `SyncChannelGateTests.No_close_reason_is_a_literal_outside_the_contract` caught the CSS class `access-ended` in the client; the surface's classes are `access-notice*`.
- Existing Slices cases changed by the new contracts: `An_acceptance_answers_while_the_Spaces_Memberships_lock_is_held` inverted to `An_acceptance_waits_on_the_Spaces_Memberships_lock_and_completes_after_it` (its own remarks asked for that if the two locks were ever shared); six `MembershipChanged` count cases now count only lines naming their own Space (`PublishesIn`), since registration now publishes the Personal Space's Owner Membership (Q9). `A_first_request_queued_behind_a_Space_deletion_answers_the_boundary_404_never_500` went `200` once the presence insert waited on the Membership row instead of meeting the foreign key: a Membership gone by then now throws `MembershipLostException`, classified with the reference conflicts, so the pipeline re-resolves and answers the boundary `404` with its `CrossSpace` record; the presence race case now asserts that `404`.
- Whole Client project (`artifacts/test-runs/7-7-dev-client-all.log`, the layout changed for every page): 711 passed, 4 failed, 5 skipped. Three counted the panel's now always-present, empty in-panel narration as a forbidden `role="alert"`; `ForbiddenSignalSelector` now matches `[role='alert']:not(:empty)`, as other cases do (its planted-warning oracle still trips). The fourth, `The_banner_is_said_once_and_sent_is_said_only_after_the_answer`, passed on its own rerun (`7-7-dev-client-3.log`, 4 of 4): not reproduced.
- S1200 on the client `SyncConnection` (31 type dependencies): the ending logic moved to `SyncEndings` and the ping frame's construction to `SyncSockets.Ping()`.

### Completion Notes List

- Ultimate context engine analysis completed - comprehensive developer guide created.
- Implemented. Client: `4403` (or a `404` on the probe a pre-`welcome` failure makes) runs `AccessEnding`: stop dispatch, capture the person's own unsent text, one `ActiveSpaceState.Purge`, then the "Access ended." banner with the text in a `readonly` field (`AccessEndedSurface`, `AccessEnded`); `4401` is the Session end. Demotion freezes the editor (record, detach), leaves the lease, narrates inside the open panel, renders the admitted text and keeps the person's own unsent text as "not saved". A Task deleted under an open panel closes it and states it on the Board (`TaskGoneNotice`), Dismiss to the column; the Board reread path does the same. `description-editor-readonly` styled with `revoked-edge`. Host: `task-deleted` also to present connections; the Session-expiry deadline; Account deletion suspends, then ends after the erase; the accept and the Space deletion take the Memberships lock; presence insert holds the Membership row; Owner inserts publish.
- Decisions (each reversible; cut the line to reopen it):
  - Q1 (b): only the person's own unsent text is retained, computed by withdrawing their unadmitted changes from a copy of the replica; with none, the banner alone.
  - Q2 (a): while the Task panel is open the drop is narrated by a narration inside the panel (`task-detail__narration`); the latest mounted narration speaks.
  - Q3 (a): one REST read of the active Space after each pre-`welcome` failure, still current; `404` access ended, anything else continues the backoff (a `401` is the handler's).
  - Q4: copy as recommended: "Access ended.", "Your text below was not saved.", "Dismiss", "This Task was deleted." (no text) and the existing `TaskDeletedWhileEditing`.
  - Q5 (a): `4401` goes through `SessionState.SessionEndedAsync()`.
  - Q6 (a): `EndTask` tells present connections too.
  - Q7 (a): Account deletion suspends, ends `4401` after the erase commits, resumes on a refusal; a suspended Account's invalidations are held, not decided.
  - Q8 (a): separate three-pair contrast case; the UX-DR7 table amendment re-owned to UX.
  - Q9 (a): Space creation and registration publish the Owner Membership.
  - Q10 (a): create and rename drafts re-owned to UX.
  - Q11 (a): request start stamps against the latest `welcome` stamp; narration bound 2 s.
  - Q12 (a): the pushed Offer indicator re-owned to Lee.
  - Q13 (a): only the open panel's text is retained; other buffered sessions go with the purge.
  - Q14 (b) for now: `SpaceArrival.Refuse` does not purge, because a page's own `404` also comes through it; ledgered to epic 7.
  - The channel's `welcome` Role is reconciled before the rejoin, so a demoted tab never rejoins as an editor.
  - The demoted panel renders the replica's admitted text, with no REST reread.
  - Presence uses a repeatable-read hold on the Membership row instead of the Memberships lock (see Debug Log).

### File List

- `Yello.Application/Accounts/DeleteAccount/DeleteAccountHandler.cs`
- `Yello.Application/Invitations/AcceptInvitation/AcceptInvitationHandler.cs`
- `Yello.Application/Memberships/IMembershipChanges.cs`
- `Yello.Application/Memberships/ISyncSessions.cs`
- `Yello.Client/Components/AccessEndedSurface.razor` (new)
- `Yello.Client/Components/AccessEnding.cs` (new)
- `Yello.Client/Components/BoardView.Gone.cs` (new)
- `Yello.Client/Components/BoardView.Paging.cs`
- `Yello.Client/Components/BoardView.razor`
- `Yello.Client/Components/DescriptionBuffer.cs`
- `Yello.Client/Components/DescriptionEditor.razor`
- `Yello.Client/Components/DescriptionEditor.razor.cs`
- `Yello.Client/Components/DescriptionSession.cs`
- `Yello.Client/Components/DescriptionUnsaved.cs` (new)
- `Yello.Client/Components/IDescriptionView.cs`
- `Yello.Client/Components/MembershipRow.razor`
- `Yello.Client/Components/RoleNarration.razor`
- `Yello.Client/Components/SpaceArrival.razor`
- `Yello.Client/Components/TaskDetail.razor`
- `Yello.Client/Components/TaskGoneNotice.razor` (new)
- `Yello.Client/Components/TextDiff.cs`
- `Yello.Client/Layout/MainLayout.razor`
- `Yello.Client/Localisation/ClientCopy.resx`
- `Yello.Client/Pages/SpaceHome.razor`
- `Yello.Client/Program.cs`
- `Yello.Client/Sessions/SessionState.cs`
- `Yello.Client/Sessions/YelloApiHandler.cs`
- `Yello.Client/Spaces/AccessEnded.cs` (new)
- `Yello.Client/Spaces/ActiveSpaceState.cs`
- `Yello.Client/Spaces/RoleNarrator.cs`
- `Yello.Client/Sync/SyncConnection.cs`
- `Yello.Client/Sync/SyncEndedEventArgs.cs` (new)
- `Yello.Client/Sync/SyncEnding.cs` (new)
- `Yello.Client/Sync/SyncEndings.cs` (new)
- `Yello.Client/Sync/SyncInbound.cs`
- `Yello.Client/Sync/SyncOutcome.cs`
- `Yello.Client/Sync/SyncProbe.cs` (new)
- `Yello.Client/Sync/SyncReconnect.cs`
- `Yello.Client/Sync/SyncSockets.cs`
- `Yello.Client/Sync/TaskChanges.cs`
- `Yello.Client/Sync/TaskDeletedEventArgs.cs` (new)
- `Yello.Client/wwwroot/css/components.css`
- `Yello.Host/Sync/SyncConnection.cs`
- `Yello.Host/Sync/SyncEndpoints.cs`
- `Yello.Host/Sync/SyncLeaseInvalidation.cs`
- `Yello.Host/Sync/SyncLeaseRegistry.cs`
- `Yello.Host/Sync/SyncLeaseRegistry.Presence.cs`
- `Yello.Host/Sync/SyncLeaseRegistry.Suspension.cs` (new)
- `Yello.Host/Sync/SyncSessionExpiry.cs` (new)
- `Yello.Infrastructure/Memberships/MembershipChangePublisher.cs`
- `Yello.Infrastructure/Persistence/AccountRegistrationStore.cs`
- `Yello.Infrastructure/Persistence/ApplicationLocks.cs`
- `Yello.Infrastructure/Persistence/InvitationStore.cs`
- `Yello.Infrastructure/Persistence/MembershipLostException.cs` (new)
- `Yello.Infrastructure/Persistence/ReferenceConflict.cs`
- `Yello.Infrastructure/Persistence/SpaceCreationScope.cs`
- `Yello.Infrastructure/Persistence/SpacePresenceRegister.cs`
- `Yello.Infrastructure/Persistence/SpaceStore.cs`
- `Yello.Infrastructure/SpaceContentStores.cs`
- `tests/TESTING-CONVENTIONS.md`
- `tests/Yello.Tests.Architecture/AccessEndedClientGateTests.cs`
- `tests/Yello.Tests.Architecture/DesignFoundationGateTests.DescriptionEditorReadonly.cs`
- `tests/Yello.Tests.Architecture/RoleReconcileTests.cs`
- `tests/Yello.Tests.Architecture/SessionSeamTests.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.AccessEnded.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.ConcurrentEditing.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.Demotion.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.Reconnect.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.TaskDeletedWhileOpen.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.cs`
- `tests/Yello.Tests.Client/FakeYelloApi.RoleHeader.cs`
- `tests/Yello.Tests.Client/MembershipSectionTests.cs`
- `tests/Yello.Tests.Client/RoleDropTests.cs`
- `tests/Yello.Tests.Slices/Accounts/DeleteAccount/DeleteAccountHandlerTests.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.AccessEnded.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.ChangeMembershipRole.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.ChangeMembershipRoleRace.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.LeaveSpace.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.RemoveMembership.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.RemoveMembershipRace.cs`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md`
- `_bmad-output/implementation-artifacts/deferred-work.md`
- `_bmad-output/implementation-artifacts/sprint-status.yaml`
- `_bmad-output/implementation-artifacts/7-7-access-ends-while-the-door-is-still-open.md`

## Change Log

- 2026-12-12: Story created (create-story). Dominant finding: a disconnected client cannot hear "access ended", because a browser WebSocket hides the upgrade's `404`; without a REST probe it would show the reconciliation failure UX-DR30 forbids (Q3 (a)). Second finding: the server half of FR-34 exists since 7.3, and the client has no invalidation path at all (no purge, no announcement, the field removed rather than `readonly`); purging first would destroy the retained text unless it is captured first. 14 open questions with recommendations (Q8/Q10 re-own to UX, Q12 to Lee). Ledger entries folded: `:24-28`, `:706`, `:721`, `:797`, `:832`, `:833`, `:834`, `:835`, `:853`, `:901`, `:902`, `:908`, `:910`, `:960`, `:1187`, `:1211`, `:1214`, `:1221`, `:1226`, `:1250`, `:1290`, `:1305`. No migration expected.
- 2026-12-12: Developed (dev-story). Client access-ended path (purge, then announce; probe after a pre-`welcome` failure; `4401` to the Session end), demotion with the panel's own narration and kept unsent text, Task deleted while open, readonly editor styling; Host: present connections told of a Task deletion, Session-expiry deadline, Account deletion suspend/end after commit, Memberships lock in the accept and the Space deletion, presence held on the Membership row (gone answers the boundary `404`), Owner inserts publish. 22 ledger entries closed or re-owned; one new entry (Q14) to epic 7. One full run without the browser suite: 3249 passed, 0 failed, 13 skipped. Status review.
- 2026-12-12: Code review (bmad-code-review, three layers over `3769c8f..HEAD`). 49 raw findings, 33 unique: 9 patched, 15 deferred as low (ledgered to epic 7, UX and sweep), 9 dismissed. Dominant finding: the deleting tab could tell itself "This Task was deleted." when the `task-deleted` frame, now sent to present connections, overtook its own DELETE answer. Also: a demotion after a refused batch could relabel other people's text as the person's own and carry it past the purge; the re-read and Dismiss focus paths; the AC1 resend plant run (red, restored). One full run with the browser suite: 3982 total, 3964 passed, 0 failed, 18 skipped (`artifacts/test-runs/7-7-access-ends-while-the-door-is-still-open-review.log`). Status done.
