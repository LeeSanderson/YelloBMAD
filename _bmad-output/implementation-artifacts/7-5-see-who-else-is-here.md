---
baseline_commit: c5f6b8e588173d0619eaf00e20ee3cd19c9a9bd4
---

# Story 7.5: See who else is here

Status: done

Epic: 7 — Write the same Task at the same time, and lose access the moment access ends (the fifth of eight stories)
Story key: `7-5-see-who-else-is-here`

**Requirements owned.** Story Coverage Index (`epics.md:390`): **FR-32**, **NFR-3** (the Presence clause), **UX-DR34**, **UX-DR38**. Also carried:

- **NFR-9** (`prd.md:757`): Presence is announced to assistive technology and never carried by colour or position alone.
- **NFR-8** (`prd.md:736-750`): 10 editors per Task, 50 concurrent Sessions per Space. Presence is not bounded by the editors bound: a Viewer, or an 11th person refused an editing lease, is still present (`epics.md:2523`).
- **AD-8 / AD-10 / AD-14 / AD-25** (`ARCHITECTURE-SPINE.md:132-137`, `:150-154`, `:182-184`, `:277`): the lease is checked per frame; no timer touches the database; no backplane; per-Task counts live in the process-local lease registry, in memory, because they are not rows.
- **Test design** (`test-design-qa.md`): **P-8** (`:374`, P1, INT: Presence appears within 2 s and disappears within 10 s), **I-16** (`:349`, P1, INT: Presence never reveals activity in another Space), **X-7** (`:357`, P1, E2E, risk R16: Presence and permission notices through ARIA live regions, never colour or position alone). **No P0 item names Presence.**
- **UX**: `DESIGN.md:321`, `:393`, `:451`, `:463-464`, `:471`, `:516`, `:522`; `EXPERIENCE.md:209-210`, `:383-389`; mockups `board.html:68-69,109`, `task-detail.html:82-96`.

**Not in scope, so later stories own it:**

- "Disconnected" copy, the Board's "updates have stopped" statement, and reconnection reconciliation (7.6). 7.5 only makes sure that a dropped connection's Presence disappears for everyone else.
- Purge-before-announce on lease invalidation, the "Access ended." banner, and assertive permission announcements (7.7). 7.5 registers its own state and live region with the existing Space purge, so that 7.7 has something to order.
- The revocation suite's timing gate (7.8).
- Board push of other people's Task edits (still "epic 7" in the ledger). Presence counts reach the Board. Task content does not.

## Ledger entries carried in (`deferred-work.md`)

Every open entry whose owner names story 7.5 is decided here. The dev phase updates each ledger line with the outcome (CLOSED, RE-OWNED or ACCEPTED, dated, with the test or the reason).

| Ledger line | Severity | Entry | What 7.5 does |
|---|---|---|---|
| `:59` | low | The translucency gate: `opacity` on an element whose colour comes from a token makes the contrast figures fiction. Its 2.7 closure says "Story 7.5's presence … widens the gate deliberately". | **Widen deliberately** (AC7, Q6). The arrive fade is one named `@keyframes`, used only by the Presence indicator. The settled state is opaque, so every contrast figure stays true. The gate admits that keyframe by name and nothing else, and a plant proves it. |
| `:315` | low | Two newcomers racing at the 50-Sessions-per-Space bound can both be admitted (re-owned from 2.9). | **Close** (AC9, Q7). Only the newcomer path is serialised, by an Exclusive application lock per Space taken just before the count that may lead to an insert. A refresh by an Account already present takes no lock. A RACE case forces the overlap on `LCK_M_%`. |
| `:842` | low | "Live session" in the removal confirm means presence within 15 minutes, not an open editor. | **Close as accepted** (Q8). The confirm is about a Space. FR-32 Presence is about a Task. "In this Space now" (request recency) is the honest wording, and it is already the copy. |
| `:1002` | low | The tombstone avatar has one consumer. 7.2 re-owned it to 7.5's panel header. | **Re-own to UX, with `:1019`** (Q9). No present participant can be a deleted Account: deletion ends the Account's connections, so Presence never renders a tombstone. |
| `:1023` | low | Nothing gates the tombstone's size against the live avatar's. | **Close** (AC7, Q9). An Architecture gate holds `.avatar-tombstone` and `.assignee-avatar` to the same size tokens, proved against a plant. The panel header uses the live avatar. |
| `:1202` | low | A tab that only sends frames drops out of the concurrent-Sessions count after 15 minutes. | **Close** (AC9, Q10). A `present` frame and a `changes` frame already open a unit of work. Inside it they refresh the Account's `SpacePresence` row when less than half the window remains. They only refresh: they never count and never refuse. A ping still touches nothing (AD-10). |

Not 7.5's: `:61` (the Presence-count size rationale) is owned by a DESIGN.md amendment. 7.5 uses the token as declared and leaves the entry alone. `:1019` stays with UX.

## What already exists — do not rebuild it

| Concern | Where it lives today | What 7.5 does with it |
|---|---|---|
| The channel and lease | `Yello.Host/Sync/`: `SyncLeaseRegistry` (`_connections` by `(AccountId, SpaceId)` `:34`, `_editors` by `(SpaceId, TaskId)` `:36`, one `Lock _gate` `Guarded` `:365-374`, `TryJoin` `:109-137`, `Remove` `:83-99`, `Invalidate` `:174-189`, `DecideAsync` `:253-309`, `EndTask` `:223-239`, `EndAll` `:245`). `SyncLease` (`AccountId`, `SpaceId`, `Role`, Session stamps; **no MembershipId and no name**). `SyncConnection` (one receive loop, one frame at a time, `Send`, `Relay` `:144-150`, which drops a relayed frame when `!lease.IsUsable`; `_editing` is locked). `SyncOutbox` (single-reader channel). `SyncOptions.IdleLimit = 75 s` (`SyncOptions.cs:17`), enforced by `CancelAfter` on the wait, reset per message. | Add Presence entries keyed `(SpaceId, TaskId)` beside `_editors`, under the same `_gate`. Send Presence through `Relay`, so an invalidated lease receives nothing. Add the Presence silence deadline (Q2). |
| Dispatch | `SyncFrameDispatcher.cs:48-85`, known-type whitelist `:95` (`join`, `leave`, `changes`, `ping`); `.Joining.cs:122-153` (judge → bound → `BootstrapAsync` through `Judge.BeginAsync`, which ends `access-ended`/`role-changed` on a mismatch); `.Judge.cs:236-284`. | Add `present` / `absent` to the whitelist. Handle `present` in a unit of work that reads the Task (same Space) and the caller's MembershipId (Q3). |
| Contracts | `Yello.Contracts/Sync/*Frame.cs` (sealed records, `Type` init from `SyncFrameTypes`), `SyncFrameTypes.cs`, `SyncProtocol.Current = "yello.sync.v1"`, `SyncFrameCatalogue.cs:19-23` (`join` ⇔ `TaskRoutes.DescriptionState`, `changes` ⇔ `TaskRoutes.DescriptionChanges`). Web JSON (camelCase). | New `PresentFrame(TaskId)`, `AbsentFrame(TaskId)` and `PresenceFrame(TaskId, Others)`. Catalogue `present` ⇔ `GET TaskRoutes.Task`. Additive under v1, with an AD-8 note, as 7.4 did for `task-deleted`. |
| Labels | `Yello.Contracts/Memberships/MembershipLabels.cs` (`Disambiguate` `:43-63`, `Initials` `:71-83`). Client `Spaces/SpaceAssignees.cs` (`:29`) builds `AssigneeChoice(MembershipId, Label, Initials)` from `GET` assignees. That route is open to every Role and lists every Membership of the Space, Viewers included, with no address and no Role (`ListAssigneesHandler.cs:8-9`, `MembershipStore.Assignees.cs:40`). `BoardView` already holds the map and passes `Assignees` to columns and cards. | Presence names come from this map, keyed by MembershipId (Q3). **No name and no email ever goes on the wire in a Presence frame.** |
| Avatars | `Components/AssigneeAvatar.razor` (`Named` → `role=img aria-label` "Assigned to {label}", otherwise `aria-hidden`); `.assignee-avatar` `components.css:2419-2438`; `DeletedAccountAvatar.razor`, `.avatar-tombstone` `:2645-2664`. | Reuse `AssigneeAvatar` in the panel header with a label parameter, so it never says "Assigned to" (AC4). |
| Board and card | `BoardView.razor(.cs)` (`<LiveAnnouncement>` `:73`, columns `:135-181`, panel `:183-210`, `Say` `:490-497`, `Purge` `:352-363`, `RegisterPurge` `:272`). `BoardColumn.razor:80-114`. `TaskCard.razor` (meta row `:73-96`, mono `type-meta`; **`ShouldRender` `:262-274` compares a `CardInputs` record `:342-357`**). `.task-card__meta` `:1133-1144` (wraps). No virtualisation (gate `BoardPagingGateTests:51`). | Thread a per-Task Presence count into the card. **Add it to `CardInputs`**, or the card never redraws. The indicator goes in the meta row before the Assignee avatar, in `.type-presence-count` (sans), never inheriting `type-meta` (mono). |
| Task panel | `TaskDetail.razor` (dialog; `.task-detail__head` with `h2` and Close; `DescriptionEditor` `:320`; its own `role=status` refusal paragraph `:333`; focus to Close on first render `:548-555`; Esc `:654-709`). Open and close in `BoardView.razor.cs` `OpenTask` `:136-152`, `Open` `:157-178` (replaces the panel, never stacks), `Close` `:184-196`, `PurgePanel` `:218`. | Presence goes in the header (`DESIGN.md:471`). Send `present` on open and on a replaced panel, and `absent` on close. Add a second polite region for Presence only. |
| Live regions | `Components/LiveAnnouncement.razor` (two `visually-hidden role=status aria-live=polite` paragraphs; alternates so a repeated sentence is said again; `Text=null` clears both). `RoleNarration` / `RoleNarrator` (assertive, never throttled). **No debounce helper exists.** | Presence gets its own `LiveAnnouncement` inside the panel. Debounce with a cancellable `Task.Delay` (the `FlushWindow` precedent, `DescriptionEditor.razor.cs:235`). No timer type. |
| Typing | `description-editor.js` `attach()`: the `input` listener schedules `Absorb` after the next frame. `DescriptionEditor.razor.cs` `[JSInvokable] Absorb()` `:88-98`. **No typing state and no callback to `TaskDetail`.** | Record the last input instant in `Absorb` and expose it to the panel (AC6). |
| Client sync | `Yello.Client/Sync/SyncConnection.cs` (scoped; `_editors`; `SpaceChanged` `:183-190`; reconnect loop `:195-220` re-sends `join` before publishing the socket `:222-278`; heartbeat `SyncSockets.HeartbeatAsync` every 30 s `SyncSockets.cs:15,24`; `Purge` `:157-181`). `SyncInbound.DispatchAsync` `:115-137` **routes only frames whose `taskId` names a held editor link; anything else is dropped**. | Add a Presence route in `SyncInbound`, a resend of the held `present` on reconnect, and the faster heartbeat while presence is held (Q2). |
| Space purge | `Spaces/ActiveSpaceState.cs` `RegisterPurge` `:139-148`, `Purge` `:175-208` (cancels `Token`, runs registrations, raises `Changed`). Its doc comment (`:33-57`) says Epic 7 registers here and adds "no second purge mechanism". | The client Presence state registers here. |
| `SpacePresence` (NFR-8, a different thing) | `Yello.Domain/Spaces/SpacePresence.cs` `(SpaceId, AccountId, ExpiresAt)`; `Yello.Infrastructure/Persistence/SpacePresenceRegister.cs` (`Window` 15 min `:51`, `RefreshBelow` 7.5 min `:56`, `TryEnterAsync` `:70-111`, count `:80-87`, `EnterAsync` `:137-151`); port `ISpacePresenceRegister`, whose only caller is the pipeline (gate `RefusalBoundaryGateTests.cs:575-580`). `MembershipResponse.InSpaceNow`. | **Do not reuse it for FR-32.** It is a 15-minute Session counter in the database. FR-32 Presence is per Task, in memory. Touch it only for `:315` and `:1202` (AC9). Name the new client and Host types so that they never collide with `SpacePresence` (Q11). |
| Gates | `SyncChannelGateTests` (`FrameTypes` `:50-53`, `The_frame_vocabulary_is_exactly_the_contracts` `:142`, `Every_frame_serialises_to_its_locked_shape` `:159` with the locked JSON `:166-180`, `The_channel_is_held_by_named_members…` `:219`, `The_editor_bound_is_read_from_the_bound_registry…` `:244`); `ConcurrentEditingContractGateTests`; `SpaceResolutionSeamTests.No_production_code_introduces_a_cache` `:254`; `ClientStaticStateGateTests` (scoped only); `DesignFoundationGateTests.Drag.cs` translucency `:128`, `:141` (**it already plants `.presence-dot { opacity: 0.5 }`** `:152`, so mind the class name); `Reduced_motion_neutralises_every_transition_and_animation` `:1512`; `No_user_visible_string_literal_appears_in_a_component` `:1312`; `DesignFoundationGateTests.Labels.cs` `The_card_metadata_row_wraps_and_never_scrolls_sideways` `:113`; contrast pairs `ColorTokenContrastTests.cs:125-126`. | Extend each that a new frame, class or keyframe touches. |
| Tests | Slices: `tests/Yello.Tests.Shared/SyncWire.cs` (`ConnectAsync`, frame builders, `SyncSocket.ReceiveUntilAsync`, `IdleLimitSetting = "Sync__IdleLimit"`); `ActiveSpaceEndpointTests.Sync.cs` (`SyncWorldAsync` `:967`, `JoinedEditorAsync` `:996`, the Viewer case `:280`, the Membership-change close `:725`, the idle case `:835`, the log case `:935`); `Sync/SyncLeaseRegistryTests.cs` (direct registry, `BeforeAdmission` hook). Isolation: `SyncCases.cs`, `IsolationCases.Sync.cs`, `SyncSurfaceTests.cs` (catalogue-driven). Revocation: `RevocationCases.Sync.cs`. Client: `FakeSyncHub.cs` (multi-page, `ConnectAsync` `:111`, `Join` `:231`, `Relay` `:325`, `Upstream`/`Downstream`), `FakeYelloApi.Sync.cs`, `KeyboardHarness.RecordAnnouncements` / `WaitUntilSaidAsync` (`:29`), `DescriptionEditorTests.ConcurrentEditing.cs` (`TwoPagesOnOneTask`, `OpenPanelOnHubAsync` `:396-404`). | Reuse all of it. Add no container-backed fixture. |

## Story

As someone editing a Task,
I want to know who else is on it,
So that I understand why the text is moving.

## Acceptance Criteria

1. **Presence is carried on the sync channel, in memory, per Task, for every Role** (FR-32; AD-8, AD-10, AD-14, AD-25; Q1, Q3, Q4).
   - **Inbound** `present { taskId }` says "I have this Task open". `absent { taskId }` says "I closed it". **Outbound** `presence { taskId, others[] }`, where `others` is the list of **MembershipIds** of the other participants. Each is a Contracts record with its `SyncFrameTypes` value. They are added to the dispatcher's whitelist, the frame vocabulary gate and the locked-shape snapshot. The catalogue maps `present` ⇔ `GET TaskRoutes.Task`. `absent` reaches no Space data, so it is not catalogued.
   - `present` needs `ReadProjectsAndTasks` only, so a Viewer is present. It is judged against the lease like every frame. It runs in one unit of work (`Judge.BeginAsync`), which reads that the Task exists **in the lease's Space** and reads the caller's own MembershipId. A Task that is missing or in another Space answers `refused { taskId, not-available }`, byte-identical to a Task id that exists nowhere, and changes nothing.
   - A connection is present on **at most one Task**. A `present` for another Task first removes it from the previous one. An `absent` for a Task it is not present on is a no-op. Closing the connection (any reason, `Remove`) removes its presence.
   - **Fan-out:** after any change to who is present on `(SpaceId, TaskId)`, every connection of that Space whose lease is usable receives `presence { taskId, others }` through `Relay`. `others` is computed **per recipient**: it holds the distinct MembershipIds present on the Task **excluding the recipient's own Account** (all of that Account's tabs). It is a full state for the Task, never a delta. An empty `others` means "nobody else".
   - **Snapshot:** a connection receives one `presence` frame for each Task of its Space that has anyone present, immediately after `welcome`, once it is confirmed (`ConfirmAsync`). This lets the Board draw counts without asking.
   - The state lives in `SyncLeaseRegistry`, under its existing `_gate`, keyed `(SpaceId, TaskId)`. Nothing is written to the database for Presence (AD-25 precedent). No timer, no sweeper and no hosted service (AD-10 gates stay green). No backplane (AD-14).
   - A refused editing lease (`edit-refused` at the bound, or a Viewer's `insufficient-role`) leaves Presence untouched (`epics.md:2523`).
   - Logs carry `SpaceId`, the frame `type` and, where they already do, `TaskId`. They never carry a name, an email or a MembershipId list (NFR-6, I-17). The existing log case covers a session that sends `present`.

2. **Appears within 2 seconds; disappears within 10 seconds without the participant acting** (NFR-3; P-8; Q2).
   - **Appear:** `present` sent on one socket, to `presence` received at another socket of the same Space naming that Membership, takes ≤ **2 s**. This holds equally for a `present` re-sent after a reconnect.
   - **Disappear, three causes**, each ≤ **10 s** from the cause to the other socket receiving a `presence` without that Membership:
     - an `absent` (closing the panel);
     - a closed socket (closing the tab, switching Space, signing out, `access-ended`, `role-changed`, `session-ended`);
     - **a silent drop** (the peer stops sending and never closes). While a connection holds Presence, the client heartbeat runs every **3 s** instead of 30 s. The server drops that connection's **Presence only, not the connection** once **8 s** pass with no inbound message. It does this with a `CancelAfter` registration reset per message, the same mechanism as the idle limit, so no timer type is added. The 8 s is a `SyncOptions` value (`PresenceSilence`), so tests can lower it. The 75 s idle limit and its close are unchanged.
   - Slices, in a `DisableParallelization` collection, traits `NFR-3`, `FR-32`: one case per cause, at the **default** settings, asserting the bound by the clock (P-8). Further cases with `PresenceSilence` lowered may check behaviour, never the bound.
   - A Membership removed while present: the removed connection closes `access-ended`, and the other sockets receive a `presence` without it. Add the row to the revocation suite's Sync expectations only if a row already observes the socket. The timing gate is 7.8's.

3. **Presence shows only Memberships of the same Space and never reveals activity in another Space** (FR-32; I-16; UX-DR38; `TESTING-CONVENTIONS.md:193`).
   - An Account that is a Member of Spaces A and B and is present on a Task of A: no connection in B receives a `presence` frame that names it, and B's snapshot is empty. Assert this over the wire and validate it against a **planted** signal (the same Account present on a Task of B is seen), so the absence is proved.
   - `presence` carries MembershipIds. A MembershipId is scoped to one Space, so nothing in a frame correlates an Account across Spaces. **No AccountId, no name and no email appears in any Presence frame.** A contract gate locks the shapes to `{ type, taskId }` for `present`/`absent` and `{ type, taskId, others: [guid] }` for `presence`.
   - Isolation rows (`IsolationCases.Sync.cs`): `present` on a Task of another Space on a valid lease answers `refused not-available`, byte-identical to an unknown id, and no `presence` frame reaches either Space. Because the catalogue now maps `present` to `GET TaskRoutes.Task`, that route's existing rows gain a real Sync expectation run over a socket (`SyncRunner`). No row is left pending (GATE-003).

4. **The panel header shows who else is here: a dot plus a count, display names and initials only** (FR-32; UX-DR34; NFR-9; `DESIGN.md:463-464`, `:471`; Q3, Q5).
   - When at least one other Membership is present, `.task-detail__head` shows the Presence indicator: a 6px dot (`{colors.presence}`, `{spacing.2}`, `aria-hidden`) **plus** the count string in `.type-presence-count`. Up to **4** avatars follow (`AssigneeAvatar`, initials from `MembershipLabels`, labelled with the disambiguated display name through a new label parameter, never "Assigned to …"), then "+N" for the rest. The avatars sit in a list whose accessible name is the Presence copy. With nobody else present, nothing renders: no empty dot, no "0".
   - The count is the number of distinct Memberships with the Task open **including you** (others + 1), as in the mockup (`task-detail.html:82-96`). The copy is `PresenceCount` with the plural forms the copy gate requires (Q5).
   - Names resolve from `SpaceAssignees` by MembershipId. A MembershipId missing from the held map (someone who joined the Space after the Board loaded) triggers **one** re-read of the assignees list. Until it answers, that participant counts but shows no avatar. Nothing ever falls back to an email address or an AccountId.
   - Browser: two pages on `FakeSyncHub` (extended for Presence) open the same Task. Each shows the dot **and** the text "2 …". The avatar's accessible name is the display name. No email string appears anywhere in the panel or in `window.__said`, and that absence is validated against a planted email (the plant makes the assertion fail).

5. **Cards show Presence visually, with no live region** (FR-32; NFR-9; UX-DR38; `epics.md:2596-2599`; `DESIGN.md:451`).
   - A card whose Task has anyone present (counting you, if you have it open) shows the dot plus the count string in the meta row, before the Assignee avatar, in `.type-presence-count`. With nobody, it shows nothing. The meta row still wraps and never scrolls sideways at "10 …" (the existing `Labels.cs:113` gate covers the row).
   - The count is threaded `BoardView` → `BoardColumn` → `TaskCard` and **added to `CardInputs`** (`TaskCard.razor:342-357`), so a change redraws exactly the cards whose count changed.
   - **No card change reaches any live region.** Browser: Presence changes on five cards in a burst, and `window.__said` records nothing (validated against a planted announcement). A code comment states the reason in the code's own words: card announcements scale with the Board, not with the 10-editor bound.

6. **The open Task's settled count is announced politely, debounced ~5 s, and suppressed while typing** (UX-DR38; NFR-9; X-7; `epics.md:2601-2608`; Q5, Q12).
   - The panel holds its own `LiveAnnouncement` for Presence (polite). Each Presence change restarts a **5 s** debounce (cancellable `Task.Delay`, cancelled by `ActiveSpace.Token` and by closing the panel). When it fires, the settled count is announced **only if** it differs from the last count announced or suppressed for this panel. Transitions in between are never announced. The baseline when the panel opens is "just you".
   - **Typing suppresses entirely:** if the description field received an input within the last **2 s** when the debounce fires, nothing is announced, and the suppressed count becomes the baseline, so it is never announced late. The visual indicator still updates.
   - The sentence is the count only: `PresenceAnnouncement` ("2 people here", or the copy for "only you" when the count falls back to 1). **It never names anyone**, so a display name and an email can never be in an utterance.
   - A code comment states why the debounce exists, in the code's own words: `polite` queues rather than coalescing, so one announcement per event would outlive its events at NFR-8's bounds.
   - The Presence region and the client Presence state are registered with `ActiveSpaceState.RegisterPurge`. A Space switch, a sign-out or an Account switch clears the region (`Text = null`), cancels the debounce and drops all counts synchronously. A `presence` frame read for a departed Space is dropped by the existing generation check.
   - Browser (the debounce is driven by Playwright's clock, `page.Clock`, or by a lowered client setting. Never sleep, `TESTING-CONVENTIONS.md:1010`):
     - five arrivals and departures within 5 s produce **one** utterance, of the settled count;
     - an arrival while the person typed within 2 s produces none, and the indicator shows it;
     - an arrival in another Task's card produces none.

7. **Typography, motion and gates** (`DESIGN.md:393`, `:516`, `:522`; ledger `:59`, `:1023`; Q6, Q9).
   - The count string uses `.type-presence-count` (`--type-presence-count-family: var(--font-system-sans)`), never the mono stack. A new Architecture gate holds every rule that styles the Presence count to the sans family token and forbids `type-meta` on the same element, proved against a plant. A comment states the reason in the code's own words: it is prose, not a system fact, and as the mandated non-colour carrier of Presence it must not inherit mono's unpredictable non-Latin fallback or its smaller effective x-height.
   - **Arrive:** the indicator fades in with `{motion.quick}`, by opacity only, through one `@keyframes` (for example `presence-arrive`). Never a slide or a transform, because either would shift the Task title. **Leave:** the indicator is removed at once (Q6). `prefers-reduced-motion: reduce` removes the fade (the existing universal reset covers it, and the reduced-motion gate stays green).
   - **The translucency gate widens deliberately (`:59`):** keyframes become part of the scan, and one keyframe animating `opacity` on an element whose colour comes from a token is admitted **by name**, only when its final state is fully opaque and it is used only by the Presence indicator. A plant of a second, unnamed opacity keyframe on a token-coloured element is caught. A plant of `opacity: 0.6` on the settled indicator is caught. The existing `.presence-dot` plant case keeps its meaning. If the class name collides, rename the plant, not the product class, and record it.
   - **The avatar size gate (`:1023`):** `.avatar-tombstone` and `.assignee-avatar` declare the same inline and block size tokens. Proved against a plant.
   - No new colour, no literal, no shadow, and only the four radii (the dot is round: confirm which radius token `DESIGN.md` allows for it, or record the variance). All copy goes in `ClientCopy.resx`.

8. **The client channel carries Presence across reconnects and Space changes** (AD-8; UX-DR31).
   - `SyncConnection` holds the one Task this tab is present on. It sends `present` when the panel opens, or is replaced by another Task, and `absent` when the panel closes. After a reconnect it re-sends `present` before publishing the socket, as it re-sends `join`.
   - `SyncInbound` routes `presence` frames to a scoped client Presence store, which is keyed by TaskId, raises a change event, and is consumed by `BoardView` and `TaskDetail`. It no longer drops frames that name no editor link, but only for `presence`.
   - While presence is held, the heartbeat loop pings every 3 s, and every 30 s otherwise (Q2). It uses `Task.Delay`, so `No_client_file_polls_on_an_interval` stays green.
   - Scoped services only (`ClientStaticStateGateTests`).

9. **The NFR-8 Session bound: the newcomer race and socket-only tabs** (ledger `:315`, `:1202`; Q7, Q10).
   - `SpacePresenceRegister.TryEnterAsync`: when the Account has no live row (the newcomer path), take an Exclusive application lock `Yello/SpacePresence/{spaceId}` (the existing application-lock helper) before the count and hold it until the resolution transaction ends. An Account that already has a live row refreshes without the lock. A RACE case in Slices: two newcomers at 49, where the second is forced to wait on `LCK_M_%` behind the first. Exactly one is admitted, and the other is `409 bound-reached`. The `BoardPagingTests` RCSI case stays green.
   - A refresh-only member of the port (for example `RefreshAsync(spaceId, accountId)`), called by the dispatcher inside the units of work that `present` and `changes` already open. It updates `ExpiresAt` when less than half the window remains. It never counts, never refuses, and never inserts a row that is absent (a missing row means the bound has not admitted this Account). Admit the dispatcher by name to the port's single-caller gate (`RefusalBoundaryGateTests.cs:575-580`) and record why. A Slices case: a connection that only sends `present` frames, with the clock advanced past half the window, keeps its row live.

10. **Records.**
    - Additive dated notes in `ARCHITECTURE-SPINE.md`: under **AD-8** (the three frames, per-recipient `others`, the snapshot, one Task per connection, the Presence silence deadline); under **AD-25** (Presence is counted by the lease registry in memory, not a row, and is unbounded by the editors bound); under **AD-10** (the faster heartbeat touches no database). Form: "Note (2026-12-xx, story 7.5, additive)".
    - `TESTING-CONVENTIONS.md`: a short Presence section covering the hub's Presence controls, driving the debounce by clock, and the P-8 timing collection.
    - The ledger lines in the carried-in table, and any new deferrals with owners.
    - Comments follow `CLAUDE.md`: why, not what. No story ids, AC ids or requirement ids.

## Tasks / Subtasks

- [x] **T1. Contracts** (AC1, AC3)
  - [x] `PresentFrame`, `AbsentFrame`, `PresenceFrame` in `Yello.Contracts/Sync/`; `SyncFrameTypes.Present`/`Absent`/`Presence`; catalogue `present` ⇔ `TaskRoutes.Task`; `SyncChannelGateTests` vocabulary and locked shapes; a contract gate that Presence frames carry only `taskId` and `others: Guid[]`.
- [x] **T2. Host registry and dispatcher** (AC1, AC2)
  - [x] Registry: presence by `(SpaceId, TaskId)` → connection → MembershipId, under `_gate`; one Task per connection; removal on `Remove`; per-recipient fan-out through `Relay`; snapshot after `ConfirmAsync`.
  - [x] Dispatcher: whitelist; the `present` unit of work (Task in Space, own MembershipId, refresh of `SpacePresence`); `absent`.
  - [x] `SyncOptions.PresenceSilence` (8 s) with a per-message `CancelAfter` that drops only Presence.
- [x] **T3. NFR-8 bound** (AC9): the newcomer lock, the refresh-only member, the gate admission, the RACE case.
- [x] **T4. Client** (AC4, AC5, AC6, AC8)
  - [x] Presence store (scoped, purge-registered); `SyncInbound` route; `SyncConnection` present/absent/resend; the 3 s heartbeat while present.
  - [x] `TaskCard` indicator and `CardInputs`; the `BoardColumn` parameter; the `TaskDetail` header indicator, avatars and "+N"; the `AssigneeAvatar` label parameter; the re-read of assignees for an unknown MembershipId.
  - [x] The panel's Presence `LiveAnnouncement`, the debounce, and typing suppression (`DescriptionEditor` records the last input instant in `Absorb` and exposes it).
  - [x] Copy in `ClientCopy.resx`: `PresenceCount`, `PresenceAnnouncement` (and its "only you" form), `PresenceListName`, `PresenceMore`.
  - [x] CSS: `.presence-indicator` and its dot, the `presence-arrive` keyframe, the header layout. Tokens only.
- [x] **T5. Gates** (AC7): sans-family gate, translucency widening, avatar size gate, each with a plant restored from saved content in a `finally`.
- [x] **T6. Tests**
  - [x] Slices `tests/Yello.Tests.Slices/Sync/` (or `ActiveSpaceEndpointTests.Presence.cs`): fan-out per recipient, own Account excluded, snapshot, one Task per connection, Viewer present, refused editor still present, foreign or unknown Task refused, log case; the P-8 timing class (`DisableParallelization`); the removal case; the RACE and refresh cases.
  - [x] Registry unit cases in `SyncLeaseRegistryTests`.
  - [x] Isolation: the `present` rows and the I-16 two-Space case with its plant.
  - [x] Client: `FakeSyncHub` Presence (present, absent and fan-out across pages, plus a control to inject a `presence` frame); the AC4, AC5 and AC6 cases. Include `*TaskDetailTests*` and `*BoardViewTests*`/card classes in the filtered runs.
- [x] **T7. Docs and ledger** (AC10).
- [x] **T8. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Architecture whole. Isolation whole (the catalogue changes). Slices filtered to `*Sync*`, `*Presence*`, `*ActiveSpaceEndpointTests*`, `*SpacePresence*`/`*BoardPagingTests*`. Client filtered to the new classes, `*DescriptionEditorTests*`, `*TaskDetailTests*` and the Board card classes.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`), in the background, logged to `artifacts/test-runs/7-5-see-who-else-is-here-develop.log`.

### Review Findings

- [x] [Review][Patch] A `present` served after its connection ended (a removed Member, a role change) re-entered Presence after the end had departed it, so the ex-Member stayed shown to others until the loop ended (up to the idle limit) [Yello.Host/Sync/SyncLeaseRegistry.Presence.cs:72] — `Present` and `Welcome` now do nothing on an ended lease (`SyncLease.HasEnded`); registry case `A_present_served_after_its_connection_ended_changes_nothing`.
- [x] [Review][Patch] Presence states relayed while a recipient's lease was pending a decision were dropped and never resent, so a re-issued lease kept stale counts until the next change on each Task [Yello.Host/Sync/SyncLeaseRegistry.cs:296] — a re-issued lease in the audience is sent the Space's snapshot again (`Resnapshot`).
- [x] [Review][Patch] A panel opened or closed while a reconnect awaited its join and `present` sends found no socket, so the server kept the tab on the old Task (the 3 s heartbeat kept it alive) [Yello.Client/Sync/SyncConnection.cs:306] — after the socket is published, the difference from what was said is sent (`SyncSockets.PresenceSince`).
- [x] [Review][Patch] The UX variances for the copy ("{n} here" against "{n} editing") and the dot's radius were not in the ledger, though the story sends them to UX [_bmad-output/implementation-artifacts/deferred-work.md] — two UX entries added.
- [x] [Review][Patch] Comments added by the diff carried requirement ids, ledger line references, a Q-number and "Green today" history [components.css:2446, ISpacePresenceRegister.cs:12, DescriptionEditorTests.Presence.cs:17, PresenceTimingTests.cs:10, ActiveSpaceEndpointTests.Presence.cs:418,607, DesignFoundationGateTests.Presence.cs:118,155] — reworded.
- [x] [Review][Defer] A reconnect slower than the 5 s settle announces "Only you here" when nobody left [Yello.Client/Sync/SyncConnection.cs:319] — deferred, medium, owned by story 7.6 (reconnection reconciliation).
- [x] [Review][Defer] `Heard` runs before the first frame after a silence is served, causing two spurious fan-outs [Yello.Host/Sync/SyncConnection.cs:252] — deferred, low severity
- [x] [Review][Defer] A refused `present` leaves the client's `Own` set (3 s heartbeat, re-sent on reconnect) [Yello.Client/Sync/SyncConnection.cs:88] — deferred, low severity
- [x] [Review][Defer] `RefreshAsync` does not tolerate its row deleted between read and save [Yello.Infrastructure/Persistence/SpacePresenceRegister.cs:127] — deferred, low severity
- [x] [Review][Defer] The unknown-Membership re-read is marked asked before it succeeds [Yello.Client/Components/BoardView.Presence.cs:38] — deferred, low severity
- [x] [Review][Defer] A throttled hidden tab flaps in and out of Presence [Yello.Client/Sync/SyncSockets.cs:19] — deferred, low severity
- [x] [Review][Defer] `PresenceSilence` is not validated, and its tie to the client's 3 s beat is a comment [Yello.Host/Sync/SyncOptions.cs] — deferred, low severity
- [x] [Review][Defer] `SyncFrameCatalogue.Reaches` throws `KeyNotFoundException` for a frame without a method [Yello.Contracts/Sync/SyncFrameCatalogue.cs:44] — deferred, low severity
- [x] [Review][Defer] Each welcome scans every Space's Presence under the registry gate [Yello.Host/Sync/SyncLeaseRegistry.Presence.cs] — deferred, low severity
- [x] [Review][Defer] Presence fan-out into unbounded outboxes with no per-Task coalescing [Yello.Host/Sync/SyncLeaseRegistry.Presence.cs] — deferred, low severity
- [x] [Review][Defer] A deleted Task's Presence is not withdrawn on the server [Yello.Host/Sync/SyncLeaseRegistry.Presence.cs] — deferred, low severity
- [x] [Review][Defer] The browser burst may coalesce into one change; the 3 s pace assertion has no upper bound [tests/Yello.Tests.Client/DescriptionEditorTests.Presence.cs] — deferred, low severity
- [x] [Review][Defer] The silent-drop timing case has about 2 s of margin [tests/Yello.Tests.Slices/Sync/PresenceTimingTests.cs] — deferred, low severity
- [x] [Review][Defer] Missing blank lines before `MembershipIdOfAsync` in three test fakes [tests/Yello.Tests.Slices/Memberships/MembershipHandlerTests.cs] — deferred, low severity
- [x] [Review][Defer] The avatar size gate leaves `min-*` out [tests/Yello.Tests.Architecture/DesignFoundationGateTests.Presence.cs:160] — deferred, low severity
- [x] [Review][Defer] "+N" counts only the people the tab can name [Yello.Client/Components/PresenceIndicator.razor] — deferred, low severity
- [x] [Review][Defer] `PurgePresence` clears the region without a render [Yello.Client/Components/TaskDetail.Presence.cs:135] — deferred, low severity
- [x] [Review][Defer] A gate failure message cites `deferred-work.md:59` [tests/Yello.Tests.Architecture/DesignFoundationGateTests.Presence.cs:130] — deferred, low severity

## Dev Notes

### The shape of the story in one paragraph

The channel already knows which connections are in a Space. 7.5 adds which Task each one has open. A tab says `present` when the panel opens and `absent` when it closes. The registry, in memory, tells every connection in the Space who else is on that Task, as MembershipIds that exclude the recipient's own Account. The client turns those ids into names and initials from the assignees list it already holds. It draws a dot and a count on cards and in the panel header, and it announces only the open Task's settled count, debounced and silenced while the person types. A faster heartbeat while a Task is open, plus a silence deadline on the server, makes a vanished tab disappear within 10 seconds without any database work.

### Dominant finding: "disappears within 10 seconds" cannot be met by today's channel for a silent drop

- A closed tab, a Space switch and a closed panel all produce a socket close or an `absent`, so they are immediate.
- A silent drop (a laptop lid, a lost network with no FIN) is only noticed by the 75 s idle limit, and the client pings every 30 s. With today's numbers, NFR-3's 10 s is missed by a factor of seven.
- The fix has to stay inside AD-10 (no database on a timer) and the no-timer-type gates. A 3 s ping while Presence is held, plus an 8 s Presence-only silence deadline on the server through the existing `CancelAfter` mechanism, meets the bound. The connection, the editing lease and the idle close are untouched (Q2).
- The cost is in-memory pings only: at the 50-Session bound, about 17 small frames a second for the whole Space.

### Contradictions found (recorded; resolve only as stated)

- **C1. Does the count include you?** The story title says "who *else*" and `DESIGN.md:451` says "when others are present". The mockup counts the viewer ("2 editing" with Nadia and Ravi, `task-detail.html:82-96`). Resolved by Q4: the indicator shows only when someone else is present, and the number includes you when you have the Task open.
- **C2. "N editing" against Viewers.** FR-32 covers "editing **or viewing**", and a Viewer can never edit. DESIGN's string is "2 editing" (`DESIGN.md:393`, `:451`). Resolved by Q5 (a): "N here", recorded as a UX variance with a proposed DESIGN.md wording note (ledger to UX).
- **C3. The fade-out on leave.** `DESIGN.md:516` animates both arrive and leave. A leave fade needs the element kept after the state says the person has gone, so a departed person would be drawn for 120 ms. Resolved by Q6: fade in, remove at once.
- **C4. Who names the participants.** The lease has no name, the cache ban forbids holding names in the Host, and UX-DR34 forbids email everywhere. Resolved by Q3: the wire carries MembershipIds, and the client labels them from the assignees list it already reads.
- **C5. Two "presences".** The NFR-8 `SpacePresence` (15-minute Session recency, database) is not FR-32 Presence (per Task, live, in memory). Keep them apart in names and code (Q11). They meet only where the ledger says (`:315`, `:1202`).

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in Completion Notes and the Change Log. None is [LEE].

1. **How Presence travels** (AC1).
   - **(a) Recommended:** `present`/`absent` inbound, and a per-recipient full-state `presence { taskId, others }` to every connection of the Space, plus a snapshot after `welcome`. One Task per connection.
   - (b) Piggyback on the editing lease. Cost: Viewers and refused editors would be invisible, and FR-32 says "viewing".
   - (c) Deltas (`arrived`/`left`). Cost: ordering and reconnect bugs. A full state per Task is idempotent.
2. **Meeting 10 s for a silent drop** (AC2; dominant finding).
   - **(a) Recommended:** a 3 s heartbeat while present, and an 8 s Presence-only silence deadline (`SyncOptions.PresenceSilence`) by `CancelAfter`, reset per message.
   - (b) Accept 75 s for silent drops as 7.6's disconnection. Cost: FR-32 and NFR-3 say "disconnects".
   - (c) Lower the global heartbeat and idle limit. Cost: closes healthy Board connections that are briefly silent, and churns the reconnect loop.
3. **Names on the wire** (AC1, AC4; C4).
   - **(a) Recommended:** MembershipIds only. The client resolves them through `SpaceAssignees` and re-reads once for an unknown id. The server reads the caller's MembershipId in the `present` unit of work.
   - (b) The server reads the display name at `present` and sends it. Cost: a name on the wire and in registry memory (the cache ban, and staleness after a rename).
   - (c) AccountIds. Cost: a global id correlates an Account across Spaces (FR-32's cross-Space clause).
4. **What the number counts** (AC4, AC5; C1).
   - **(a) Recommended:** distinct Memberships with the Task open, you included when you have it open. Shown only when at least one other is present (panel). Shown whenever anyone is present (card). The same Account in two tabs is one person.
   - (b) Others only. Cost: departs from the mockup, and "1 here" while you sit beside someone reads wrong.
5. **The copy** (AC4, AC6; C2).
   - **(a) Recommended:** `PresenceCount` "{n} here", and an announcement "{n} people here" / "Only you here". The announcement names nobody.
   - (b) "{n} editing", per DESIGN. Cost: tells a screen-reader user that a Viewer is editing.
   - (c) Name participants in the announcement. Cost: more utterance text with no gain over the visual list, plus a name-confinement surface.
6. **Motion and the translucency gate** (AC7; ledger `:59`; C3).
   - **(a) Recommended:** one named keyframe that fades in from opacity 0 to 1, admitted by name. Removal at once. A settled opacity below 1 stays forbidden.
   - (b) A CSS `transition: opacity` on mount. Cost: Blazor inserts the element already at its final state, so nothing would transition.
   - (c) No motion. Cost: departs from `DESIGN.md:516`.
7. **The newcomer race at the Session bound** (AC9; ledger `:315`).
   - **(a) Recommended:** an Exclusive application lock per Space on the newcomer path only.
   - (b) `UPDLOCK, HOLDLOCK` on every count. Cost: serialises every request's resolution in the Space.
   - (c) Accept the overshoot. Cost: the ledger has carried it since 1.6, and the bound becomes user-visible here.
8. **The removal confirm's "in this Space now"** (ledger `:842`).
   - **(a) Recommended:** close as accepted. The copy is honest about request recency, and Presence is per Task.
   - (b) Sharpen it through `ISyncSessions.IsConnected(accountId, spaceId)`. Cost: a new Host-backed read in a Membership handler for a low-severity wording entry.
9. **Avatars** (ledger `:1002`, `:1023`).
   - **(a) Recommended:** the header uses `AssigneeAvatar` with a label parameter. Re-own `:1002` to UX with `:1019` (a present participant is never deleted). Close `:1023` with a size gate.
   - (b) Fold the tombstone and the live avatar into one shared component now. Cost: churn in Invitation rows for no Presence gain.
10. **Socket-only tabs and the Session count** (ledger `:1202`).
    - **(a) Recommended:** `present` and `changes` refresh the `SpacePresence` row in the units of work they already open. Refresh only, so they never refuse.
    - (b) Refresh on ping. Cost: a database write per heartbeat, which AD-10 forbids.
11. **Naming.**
    - **(a) Recommended:** Host `SyncLeaseRegistry` members `Present`/`Absent`/`OthersOn`; client `TaskPresence` (store) and `PresenceIndicator` (component); CSS `.presence-indicator`, `.presence-indicator__dot`, `.presence-indicator__count`. Nothing named `SpacePresence*` on the FR-32 side.
12. **What "typing" means** (AC6).
    - **(a) Recommended:** an input in the description field within the last 2 s when the debounce fires. The suppressed count becomes the baseline, so it is dropped, not deferred.
    - (b) The field has focus. Cost: someone reading with the caret in the field would never hear Presence.

### Architecture compliance (must)

- **AD-8**: Presence frames are judged against the lease like any frame. The fan-out goes through `Relay`, so a pending or invalidated lease receives nothing. This is what 7.7's purge-before-announce relies on.
- **AD-10**: no database on a timer. Heartbeats and the silence deadline are in memory. `No_production_code_runs_on_a_timer_or_as_a_hosted_service` and `No_client_file_polls_on_an_interval` stay green unchanged.
- **AD-14 / AD-25**: Presence lives in the process-local registry. No backplane. A process restart loses it, and clients re-send `present` on reconnect.
- **AD-1 / AD-3 / AD-20**: Role decisions stay in the dispatcher's judge. `present` declares `ReadProjectsAndTasks` through the catalogue.
- **UX-DR34**: no email anywhere on the Presence path. Names come only from the assignees list.
- **UX-DR38**: polite; settled count only; open Task only; suppressed while typing; no cross-Space information.
- **NFR-6 / I-17**: no names, emails or id lists in logs.
- **No new NuGet package and no new project.** No EF migration (the application lock and the refresh use existing tables).

### Traps

- **T1. `TaskCard.ShouldRender`** compares `CardInputs`. A count passed as a parameter but missing from the record never redraws.
- **T2. `SyncInbound` drops frames without an editor link.** `presence` must get its own route, or the Board never hears it.
- **T3. Thread safety.** Registry state changes only under `_gate`. Sends go through each connection's outbox. Never write to another connection's socket from the frame loop.
- **T4. Per-recipient `others`.** A frame broadcast as-is would tell each person that they themselves are "someone else", and would expose the recipient's other tabs.
- **T5. The silence deadline drops Presence, not the connection,** and must be re-armed by every inbound message (including `pong`-provoking pings). Do not reuse the idle token.
- **T6. The translucency plant already uses `.presence-dot`.** Keep its meaning. Do not name the product class so that the plant changes behaviour silently.
- **T7. Copy gates.** Every string goes in `ClientCopy.resx`. The count is prose in the sans family.
- **T8. Planted violations** are restored from saved content in a `finally`, never with `git checkout`, `git restore` or `git reset`.
- **T9. Leftover `Yello.Host.exe`** locks the build. Check `Get-Process Yello.Host`.
- **T10. Timing cases** go in a `DisableParallelization` collection. The P-8 bound is asserted at default settings. Lowered settings check behaviour only. Never `Task.Delay` to synchronise a test.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| Fan-out per recipient, own Account excluded, snapshot, one Task per connection, Viewer and refused editor present | Slices | INT | P1 | FR-32, AD-8 |
| Appear ≤ 2 s; disappear ≤ 10 s on absent, close and silent drop (P-8) | Slices (timing collection) | INT | P1 | NFR-3, FR-32 |
| Foreign or unknown Task refused byte-identically; two-Space I-16 with plant | Isolation, Slices | INT | P1 | FR-32, AD-20 |
| Frame shapes carry only `taskId` and MembershipIds | Architecture | ARCH | P1 | FR-32, UX-DR34, AD-19 |
| Panel dot plus count, avatars, no email (plant) | Client | E2E | P1 | FR-32, NFR-9, UX-DR34 |
| Cards visual only, no utterance (plant) | Client | E2E | P1 | NFR-9, UX-DR38 |
| Debounced settled count, typing suppression, purge clears | Client | E2E | P1 | UX-DR38, NFR-9 |
| Sans family gate, translucency widening, avatar size gate (plants) | Architecture | ARCH | P2 | UX-DR38 (typography), NFR-9 |
| Newcomer race at the Session bound; socket-only refresh | Slices | INT | P2 | NFR-8 |

- **ATDD:** build, then confirm the new scaffolds are discovered with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Architecture and Isolation whole; then one full run without the browser suite, in the background.
- **Review:** one final full run including the browser suite.
- Reuse `MigratedDatabaseFixture`, `HostPool`, the isolation world, `ClientSurfaceFixture` and `FakeSyncHub`. Add no container-backed fixture.

### Previous story intelligence (7.4, 7.3)

- New frames are additive under `yello.sync.v1`, with an AD-8 note and the locked-shape snapshot updated (7.4's `task-deleted`). Frame types and close codes are `public static` properties in Contracts (S2339 forbids public constants).
- Post-commit and cross-thread work: the registry marks first and sends off the publishing thread (Trap T4 of 7.3). The connection's own maps are touched under its lock, and 7.4's review deferred a `_serving` publication race. Do not widen it.
- S1200 (class coupling) shaped 7.4's placements. Expect partial classes (`SyncLeaseRegistry.Presence.cs`, `SyncFrameDispatcher.Presence.cs`, `TaskDetail.Presence.cs`) and keep the dispatcher's new members out of already-full types.
- 7.3's final run caught a browser class that the filtered runs skipped (`TaskDetailTests`), and 7.4's reran Slices and Client alone after a low-memory kill. Include the panel and card classes in filtered runs. Run the full suite with `--max-parallel-test-modules 1`.
- 7.4 asserts the local budget as a frame count (Lee's Q2). Presence must add no work to the keystroke path: recording the last input instant in `Absorb` runs after the paint, which is acceptable. Do not add a .NET call on `input`.
- Opt-in sync routing in the browser fake (`InstallWithSyncAsync`): keep Presence opt-in through the hub, so single-page cases do not change.

### Git intelligence

- `91f0bd9` (7.4 review): appends read only the batch's origins. `a3278b0` (7.4 dev): strict admission, origin binding, `task-deleted`, `FakeSyncHub`. `5dc3d21` (7.3 review): sign-out before a socket registers, `ConfirmAsync`. Presence's snapshot hangs off `ConfirmAsync`.

### Latest technical specifics

- No version changes. Playwright 1.62.0's `page.Clock` (`InstallAsync`, `FastForwardAsync`/`RunForAsync`) controls `setTimeout`, which Blazor WebAssembly's `Task.Delay` uses. That is one way to drive the 5 s debounce without waiting. Mind that it also drives the heartbeat and the 50 ms flush window. A lowered client setting is the alternative.
- `CancellationTokenSource.CancelAfter` is already the idle mechanism and passes the timer gates.

### Project Structure Notes

- **New:** `Yello.Contracts/Sync/PresentFrame.cs`, `AbsentFrame.cs`, `PresenceFrame.cs`; `Yello.Host/Sync/SyncLeaseRegistry.Presence.cs`, `SyncFrameDispatcher.Presence.cs`; `Yello.Client/Sync/TaskPresence.cs`; `Yello.Client/Components/PresenceIndicator.razor`; test classes as in T6; Architecture gates for the sans family and the avatar size.
- **Changed:** `SyncFrameTypes.cs`, `SyncFrameCatalogue.cs`; `SyncLeaseRegistry.cs`, `SyncConnection.cs`, `SyncFrameDispatcher.cs`, `SyncOptions.cs`, `SyncLog.cs`; `ISpacePresenceRegister.cs`, `SpacePresenceRegister.cs`; client `SyncConnection.cs`, `SyncInbound.cs`, `SyncSockets.cs`, `Program.cs`, `BoardView.razor(.cs)`, `BoardColumn.razor`, `TaskCard.razor`, `TaskDetail.razor`, `AssigneeAvatar.razor`, `DescriptionEditor.razor.cs`, `ClientCopy.resx`, `components.css`; `SyncChannelGateTests`, `DesignFoundationGateTests.Drag.cs`, `RefusalBoundaryGateTests.cs`; `FakeSyncHub.cs`; isolation rows; `ARCHITECTURE-SPINE.md`, `TESTING-CONVENTIONS.md`, `deferred-work.md`.
- **Variance:** none expected. Stop and record it if a migration or a new package becomes necessary.

### References

- `_bmad-output/planning-artifacts/epics.md:135`, `:156`, `:162`, `:278`, `:282`, `:390`, `:777`, `:782`, `:2523`, `:2572-2613` (story), `:2673-2674` (7.7 purge-before-announce)
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:72`, `:561-568` (FR-32), `:704-708` (NFR-3), `:736-750` (NFR-8), `:757` (NFR-9), `:780`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:123`, `:132-137`, `:150-154`, `:182-184`, `:277`, `:328`, `:333`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/DESIGN.md:22`, `:37`, `:97-101`, `:184-187`, `:321`, `:338-339`, `:393`, `:451`, `:463-464`, `:471`, `:492-493`, `:516`, `:522`; `EXPERIENCE.md:151-154`, `:209-210`, `:233`, `:383-389`, `:514`; `mockups/board.html:68-69,109`, `mockups/task-detail.html:82-96`; `review-isolation.md:37`, `:52`
- `_bmad-output/specs/spec-yello/SPEC.md:161-163`; `acceptance-criteria.md:324-328`; `quality-budgets.md:30-34`; `surfaces-and-journeys.md:120`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:511`, `:542`
- `_bmad-output/planning-artifacts/sprint-change-proposal-2026-09-13.md:175-178` (display names are not unique)
- `_bmad-output/test-artifacts/test-design-qa.md:183`, `:336-340`, `:349`, `:357`, `:374`; `test-design-architecture.md:230`
- `tests/TESTING-CONVENTIONS.md:193`, `:255-261`, `:360-363`, `:397`, `:987-989`, `:1003-1021`
- `_bmad-output/implementation-artifacts/7-3-the-sync-channel-that-carries-no-authority.md` (Q11, AC6, AC11), `7-4-edit-a-description-at-the-same-time-as-someone-else.md` (Previous story intelligence, Review Findings)
- `_bmad-output/implementation-artifacts/deferred-work.md:59`, `:61`, `:315`, `:842`, `:1002`, `:1019`, `:1023`, `:1202`

### ATDD artifacts - red-phase scaffolds already in the tree

Checklist: `_bmad-output/test-artifacts/atdd-checklist-7-5-see-who-else-is-here.md` (stand-ins, seed constraints, findings, and the existing gates this story must amend).

| Scaffold file | Cases | ACs | Today |
|---|---|---|---|
| `tests/Yello.Tests.Slices/Sync/PresenceTimingTests.cs` (`SyncTimingCollection`) | 2 methods, 5 rows: appear (first, after-reconnect), disappear (absent, close, silent) at the default settings | AC2 (P-8, NFR-3) | all skipped |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Presence.cs` | 13 methods, 15 rows: fan-out per recipient, snapshot, one Task per connection, Viewer and bound refusals, foreign Task refused, removal, lowered silence deadline, I-16 two Spaces with a planted signal, log, socket-only refresh (present, changes), refresh never inserts, newcomer RACE at 49, already-present fast path | AC1, AC2, AC3, AC9 | 14 rows skipped; **1 green**: `An_Account_already_present_is_served_while_the_newcomer_lock_is_held` |
| `tests/Yello.Tests.Architecture/PresenceContractGateTests.cs` | 3: locked shapes, no name/email/AccountId member, `present` catalogued to `TaskRoutes.Task` | AC1, AC3 | all skipped (reflection stand-ins) |
| `tests/Yello.Tests.Architecture/DesignFoundationGateTests.Presence.cs` | 8: sans-family gate, mixed-type markup gate + plant, `presence-arrive` keyframe, widened keyframe translucency gate + plant, avatar size gate + plant | AC7 (ledger `:59`, `:1023`) | 2 skipped; **6 green** (the three gates and their plants) |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Presence.cs` | 8: two-page panel indicator with no email (plant), unknown-id re-read, cards burst silent (plant), debounce settles once, typing suppresses, other Task never said, present/absent/reconnect, 3 s heartbeat | AC4, AC5, AC6, AC8 | all skipped |
| `tests/Yello.Tests.Isolation/IsolationCases.Sync.cs` | 2 rows: `ISO-SYNC-PRESENT-FOREIGN-SPACE`, `ISO-SYNC-PRESENT-FOREIGN-TASK-IN-OWN-SPACE` | AC3 | `PendingUntil: "7.5"` (GATE-003 at review) |

Supporting: `SyncWire` (Presence frame builders, `ReceivePresenceAsync`, `PresenceSilenceSetting = "Sync__PresenceSilence"`), `FakeSyncHub` (Presence fan-out, `ConnectAsync(api, page, membershipId)`, `PresentElsewhere`), `FakeYelloApi.Presence.cs` (`SendPresence`), `FakeYelloApi.Sync.cs` (accepts `present`/`absent`).

Green today and left active as standing gates: the newcomer-lock fast path (meaningful once the lock exists: it fails if the refresh path takes it), the mixed-type markup gate, the widened keyframe translucency gate, and the tombstone/live avatar size gate, each with its detector plant.

Dominant finding: the isolation catalogue gate (`IsolationCaseListTests.Every_route_a_frame_reaches_is_mapped_and_its_rows_run_a_socket`) is keyed by route template only, so mapping `present` to `TaskRoutes.Task` turns red every PATCH and DELETE row on that template too. Make the catalogue and the gate method-aware (GET only), and give `SyncCases.Frame` a `present` branch.

Activation order (riskiest assumption first):

1. `PresenceTimingTests.Presence_disappears_from_another_socket_within_ten_seconds` (silent), with `A_silent_present_tab_drops_out_of_the_others_and_keeps_its_connection`: the 3 s heartbeat and 8 s Presence-only deadline are the only way to meet 10 s inside AD-10.
2. The three `PresenceContractGateTests`, then amend `SyncChannelGateTests`.
3. Registry and dispatcher cases in `ActiveSpaceEndpointTests.Presence.cs`, then the rest of P-8.
4. Isolation: the method-aware catalogue gate, the two pending rows, then the I-16 Slices case.
5. NFR-8: the newcomer RACE case, then the two refresh cases.
6. Client: present/absent/reconnect, heartbeat, panel indicator, unknown-id re-read, cards, then the three debounce cases.
7. The sans-family and `presence-arrive` gates once the CSS exists.

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected and the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (dev-story, unattended cycle)

### Debug Log References

- Red-green: the Host side was written before the Slices and Architecture scaffolds were activated; their red was confirmed by the ATDD phase (skipped, stand-ins). Each was activated, run, and is green: Slices Presence (15 rows), `PresenceTimingTests` with `SyncLeaseRegistryTests` (16), Architecture whole (630 + new cases). The client scaffolds were activated after the client code existed.
- Scaffold corrections:
  - `PresenceContractGateTests`: reflection stand-ins replaced by direct references to the frame records, `SyncFrameTypes` and the catalogue; asserts `Methods` and `Reaches` too.
  - `SyncWire`, `FakeSyncHub`, `FakeYelloApi.Presence.cs`, `FakeYelloApi.Sync.cs`, `ActiveSpaceEndpointTests.Presence.cs`, `DescriptionEditorTests.Presence.cs`: literal frame types replaced by `SyncFrameTypes` and the frame records. `PresenceSilenceSetting` stays `Sync__PresenceSilence`, which is the real option path.
  - `SpacePresenceLockOf` stand-in replaced by `ApplicationLocks.SpacePresenceOf` (the name is the stand-in's `Yello/SpacePresence/{id:D}`). Stale "today no lock" doc lines removed.
  - Isolation: `IsolationCaseListTests.Every_route_a_frame_reaches_is_mapped_and_its_rows_run_a_socket` and `SyncCases.AssertNoFrameReaches` made method-aware; `SyncCases.Frame`, `SyncFrameRefused` and `SyncFrameServed` gained `present` branches; `SyncSurfaceTests.The_frame_catalogue_maps_join_and_changes_to_their_REST_routes` (reflection, counted 2 entries) rewritten as `..._join_changes_and_present_to_their_REST_requests` with direct references.
  - Isolation: `ISO-DIRECT-TASK` and `ISO-TASK-FOREIGN-ID-IN-OWN-SPACE` now seed their foreign Task in a fresh actor. Gaining the Sync surface pushed the shared world.B past the 50 Projects-per-Space bound, failing two unrelated rows (`ISO-DELETE-TASK-FOREIGN-SPACE`, `ISO-BOARD-AGGREGATE-PAGED`) at seed time.
  - Copy (Q5 a) matched the scaffold constants; no change.
  - `DescriptionEditorTests.AssertTheRecorderHearsAPlantAsync`: putting the planted region's own text back ("Board loaded.") was recorded after the same script had cleared `window.__said`, so the cards case failed on the plant's restore. The record is now cleared in a later script.
- Analyzer fixes on the way: S1200 on Host and client `SyncConnection` (welcome moved into the registry; heartbeat pace and the present/absent frame choice moved to `TaskPresence`/`SyncSockets`); S6354 (time via `TimeProvider.System`); CA1003/S3906 (plain `EventHandler`); design gates refused a fixed or sub-24px minimum height on the dot, so it is sized by padding.

### Completion Notes List

- Ultimate context engine analysis completed - comprehensive developer guide created.
- FR-32 Presence implemented end to end: `present`/`absent`/`presence` frames, per-recipient `others` (own Account excluded), snapshot after welcome, one Task per connection, an 8 s Presence-only silence deadline, a 3 s client heartbeat while present; NFR-8 newcomer lock and refresh-only `RefreshAsync`; panel header and card indicators; the debounced, typing-suppressed polite announcement; purge with the Space.
- Decisions (each reversible; cut a line to revisit it):
  - Q1 (a): `present`/`absent` in, full-state per-recipient `presence` out, snapshot after welcome, one Task per connection.
  - Q2 (a): 3 s heartbeat while present, 8 s `SyncOptions.PresenceSilence` by a per-message `CancelAfter`; a silenced connection regains Presence when next heard.
  - Q3 (a): MembershipIds only on the wire; the Board re-reads the assignees once per unknown MembershipId on the open panel only (cards show counts, not names).
  - Q4 (a): count = distinct Memberships including you; panel shows only with someone else there, card whenever anyone is.
  - Q5 (a): "{n} here", "{n} people here" / "Only you here"; list named "Also here"; "+N" named "N more people here" (singular "1 more person here").
  - Q6 (a): one `presence-arrive` opacity keyframe admitted by name; removal is instant. The dot is round through `--radius-lg` on a 6px box (`--radius-full` stays the column count's alone) - a variance from no stated dot radius in DESIGN.md.
  - Q7 (a): Exclusive app lock on the newcomer path only.
  - Q8 (a): removal confirm copy kept; ledger entry accepted.
  - Q9 (a): `AssigneeAvatar` with a `Name` parameter; tombstone entry re-owned to UX; size gate closes `:1023`.
  - Q10 (a): `present` and applied `changes` refresh the row inside their units of work.
  - Q11 (a): naming as recommended (`TaskPresence`, `PresenceIndicator`, `.presence-indicator*`).
  - Q12 (a), refined: a count is passed over when the person typed in the description at any time from 2 s before the last change until the settle fires. With "within 2 s of the settle firing" alone, an arrival while typing would be said 5 s later, after the typing had stopped, which the scaffold (and the AC's intent) forbids.

### File List

New:
- Yello.Application/Tasks/BePresentOnTask/BePresentOnTaskHandler.cs
- Yello.Contracts/Sync/PresentFrame.cs
- Yello.Contracts/Sync/AbsentFrame.cs
- Yello.Contracts/Sync/PresenceFrame.cs
- Yello.Host/Sync/SyncLeaseRegistry.Presence.cs
- Yello.Host/Sync/SyncFrameDispatcher.Presence.cs
- Yello.Client/Sync/TaskPresence.cs
- Yello.Client/Components/PresenceIndicator.razor
- Yello.Client/Components/BoardView.Presence.cs
- Yello.Client/Components/TaskDetail.Presence.cs

Modified:
- Yello.Application/Memberships/IMembershipStore.cs
- Yello.Application/Spaces/ISpacePresenceRegister.cs
- Yello.Contracts/Sync/SyncFrameTypes.cs
- Yello.Contracts/Sync/SyncFrameCatalogue.cs
- Yello.Host/Program.cs
- Yello.Host/Sync/SyncConnection.cs
- Yello.Host/Sync/SyncFrameDispatcher.cs
- Yello.Host/Sync/SyncFrameDispatcher.Writing.cs
- Yello.Host/Sync/SyncLeaseRegistry.cs
- Yello.Host/Sync/SyncOptions.cs
- Yello.Infrastructure/Persistence/ApplicationLocks.cs
- Yello.Infrastructure/Persistence/MembershipStore.Assignees.cs
- Yello.Infrastructure/Persistence/SpacePresenceRegister.cs
- Yello.Client/Program.cs
- Yello.Client/Sync/SyncConnection.cs
- Yello.Client/Sync/SyncInbound.cs
- Yello.Client/Sync/SyncSockets.cs
- Yello.Client/Components/AssigneeAvatar.razor
- Yello.Client/Components/BoardColumn.razor
- Yello.Client/Components/BoardView.razor
- Yello.Client/Components/DescriptionEditor.razor.cs
- Yello.Client/Components/TaskCard.razor
- Yello.Client/Components/TaskDetail.razor
- Yello.Client/Localisation/ClientCopy.resx
- Yello.Client/wwwroot/css/components.css
- tests/TESTING-CONVENTIONS.md
- tests/Yello.Tests.Architecture/ActiveSpaceStateTests.cs
- tests/Yello.Tests.Architecture/DesignFoundationGateTests.Presence.cs
- tests/Yello.Tests.Architecture/PresenceContractGateTests.cs
- tests/Yello.Tests.Architecture/RefusalBoundaryGateTests.cs
- tests/Yello.Tests.Architecture/SyncChannelGateTests.cs
- tests/Yello.Tests.Client/DescriptionEditorTests.Presence.cs
- tests/Yello.Tests.Client/FakeSyncHub.cs
- tests/Yello.Tests.Client/FakeYelloApi.Presence.cs
- tests/Yello.Tests.Client/FakeYelloApi.Sync.cs
- tests/Yello.Tests.Isolation/CaseRun.cs
- tests/Yello.Tests.Isolation/IsolationCaseListTests.cs
- tests/Yello.Tests.Isolation/IsolationCases.cs
- tests/Yello.Tests.Isolation/IsolationCases.SeveralSpaces.cs
- tests/Yello.Tests.Isolation/IsolationCases.Sync.cs
- tests/Yello.Tests.Isolation/SyncCases.cs
- tests/Yello.Tests.Isolation/SyncSurfaceTests.cs
- tests/Yello.Tests.Shared/SyncWire.cs
- tests/Yello.Tests.Slices/Memberships/MembershipHandlerTests.cs
- tests/Yello.Tests.Slices/Spaces/OfferOwnership/OfferOwnershipHandlerTests.cs
- tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Presence.cs
- tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceUnitOfWorkTests.cs
- tests/Yello.Tests.Slices/Sync/PresenceTimingTests.cs
- tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.cs
- tests/Yello.Tests.Slices/Tasks/AssignTask/AssignTaskHandlerTests.cs
- _bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md
- _bmad-output/implementation-artifacts/deferred-work.md
- _bmad-output/implementation-artifacts/sprint-status.yaml
- _bmad-output/implementation-artifacts/7-5-see-who-else-is-here.md

## Change Log

- 2026-12-12: Code review (bmad-code-review). 5 patches: a `present` served after its connection ended no longer re-enters Presence; a re-issued lease is sent the Presence snapshot again; a panel opened or closed during a reconnect is told once the socket is published; the UX copy and dot-radius variances are in the ledger; comments with ids and history reworded. 17 deferred (1 medium to 7.6, 16 low), 7 dismissed. One full run including the browser suite: 3898 total, 3880 passed, 0 failed, 18 skipped (`artifacts/test-runs/7-5-see-who-else-is-here-review.log`). Status done.

- 2026-12-12: Developed (dev-story). FR-32 Presence over the sync channel (three frames, per-recipient fan-out, snapshot, one Task per connection, 8 s Presence-only silence deadline, 3 s heartbeat while present), the client store, card and panel indicators, the debounced and typing-suppressed announcement, the NFR-8 newcomer lock and refresh-only member, the method-aware frame catalogue and isolation gate, the design gates, spine notes, conventions and ledger outcomes. Q1-Q12 decided as (a), with Q12 refined (see Completion Notes). One full run without the browser suite: 3215 total, 3202 passed, 0 failed, 13 skipped (`artifacts/test-runs/7-5-see-who-else-is-here-develop.log`).

- 2026-12-12: Story created (create-story). Dominant finding: NFR-3's "disappears within 10 s" cannot be met for a silent drop with the 30 s heartbeat and the 75 s idle close, so Presence gets a 3 s heartbeat while held and an 8 s Presence-only silence deadline, both in memory. 12 open questions with recommendations, none [LEE]. Ledger entries decided: `:59`, `:315`, `:842`, `:1002`, `:1023`, `:1202`. No migration expected.
