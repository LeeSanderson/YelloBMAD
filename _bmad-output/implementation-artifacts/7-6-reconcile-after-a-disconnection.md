---
baseline_commit: 8f803f4ce3137c505ce50d19815d6c7a6a5d0b72
---

# Story 7.6: Reconcile after a disconnection

Status: done

Epic: 7 — Write the same Task at the same time, and lose access the moment access ends (the sixth of eight stories)
Story key: `7-6-reconcile-after-a-disconnection`

**Requirements owned.** Story Coverage Index (`epics.md:391`): **FR-33**, **NFR-4** (the 5-minute reconnection clause), **UX-DR35** (the "disconnected on a non-editor surface" state), **UX-DR38** (the Board's debounced summary). Also carried:

- **UX-DR31** (`epics.md:275`, `EXPERIENCE.md:158-168`): the durable buffer for the reconnection window is scoped to one Space, keyed to the Session, held outside `localStorage`, `sessionStorage` and IndexedDB, and destroyed by the same triggers that purge Space-scoped state. Epic 7's implementation notes (`epics.md:487`) omit UX-DR31, but this story's AC6 is its text.
- **FR-31** (`prd.md:558`): no merge prompt, lock or stale-content warning during normal editing. The disconnected banner is a connectivity statement. It is not any of those three.
- **FR-34 boundary** (`prd.md:584-587`, `EXPERIENCE.md:242`): a removal while disconnected resolves to "Access ended." (7.7). This story must never show a sync-succeeded state before authorisation has settled.
- **AD-7, AD-8, AD-10, AD-11, AD-12, AD-14, AD-25** (`ARCHITECTURE-SPINE.md:130`, `:132-138`, `:155-157`, `:161-164`, `:168-171`, `:182-185`, `:279-280`).
- **Test design** (`test-design-qa.md`):
  - **M-6** (`:295`, **P0**, UNIT/INT, 3 cases): a 5-minute disconnect reconciles with no loss and no duplication.
  - **M-7** (`:296`, **P0**, INT): others' changes are present after reconnection.
  - **M-8** (`:297`, **P0**, INT): a reconciliation failure is reported and the text is not silently discarded.
  - **M-9** (`:298`, P0): interleaving properties. Unchanged here; it must stay green.
  - **V-13** (`:353`, P1, INT): leases do not survive a restart, and reconnection re-authorises.
  - **M-10** (`:360`, P1, E2E): no merge prompt, lock or stale-content warning.
  - **X-7** (`:357`, P1, E2E): live regions.
  - The NFR-plan row "Reliability — convergence … 5-min reconnect" is **P0** (`test-design-qa.md:206`, `test-design-architecture.md:287`).
  - M-6's UNIT half is already green in `Yello.Tests.Merge` (`ScaleConformanceTests.cs:26-36`, `ExactlyOnceConformanceTests.cs`, `MergeBudgetTests.cs:65`). 7.6 owns the INT halves of M-6, M-7 and M-8 (7.1's story, lines 28 and 34).
  - No test id covers the banner, the buffer's storage and purge, the stale Board or the "N Tasks changed" debounce. This story coins its cases under the requirement traits.
- **UX**: `EXPERIENCE.md:99`, `:109`, `:158-168`, `:227-242`, `:248-256`, `:278`, `:381-390`; `DESIGN.md:322`, `:360`, `:464-476`, `:491-492`, `:501`, `:508`.

**Not in scope, so later stories own it:**

- A removal or demotion that lands while disconnected: "Access ended.", purge before announce, the `readonly` editor and the banner focus (7.7). 7.6 must leave a `4403 access-ended` close on the path 7.7 builds, and must not route it to the reconciliation failure.
- The revocation suite's timing gate (7.8).
- Tombstone collection (see the ledger table: re-owned to Lee).

## Ledger entries carried in (`deferred-work.md`)

Every open entry whose owner names story 7.6 is decided here. The dev phase updates each ledger line with its outcome (CLOSED, RE-OWNED or ACCEPTED), dated, with the test or the reason.

| Ledger line | Severity | Entry | What 7.6 does |
|---|---|---|---|
| `:369` | medium | Transport failures, 5xx and malformed answers render the Space-boundary refusal page ("Not available."), with no retry | **Close** (AC10). A failure that is not a refusal says the server could not be reached and offers Try again. The `403`/`404`/`409` refusal page is unchanged. |
| `:1157` | low | Deleted characters are never collected | **Re-own to Lee** (Q9). With no collection, the server keeps every tombstone, so a client away for any length of time can still reconcile. Collecting needs a causal-stability window and a conformance-suite change. Today's cost is within budget (p95 49.8 ms native; the browser path is measured by 7.4's P-7). Whether to build it is a product decision. |
| `:1180` (editor half) | medium | Editors are served every deleted character in the state | **Re-own to Lee, with `:1157`** (Q9). It disappears only when tombstones are collected. |
| `:1182` | low | A failed batch is retried only by the next input, blur, Esc or close | **Close** (AC4, AC9). Pending changes are resent when the connection comes back, with no keystroke needed. |
| `:1184` | low | A server change the client refuses (`Diverged`) is ignored | **Close** (AC5). A divergence re-bootstraps the replica and keeps the pending text. If that fails, the reconciliation-failure state is shown. |
| `:1186` | low | A failed read shows an editor only the heading and a Viewer "No description." | **Close** (AC10). A failed read says so and offers Try again. "No description." is kept for a description that really is empty. |
| `:1204` | low | After a reconnect the editor keeps its replica and ignores the new `joined` state | **Close** (AC4). The rejoin's answer is consumed, and others' changes arrive without the editor typing (M-7). |
| `:1208` | medium | A rejoin's answer is dropped (`edit-refused`, `refused`), and the next batch is withdrawn as `not-joined` | **Close** (AC5). |
| `:1209` | medium | Relays dropped while a lease is pending are not replayed when it is re-issued | **Close** (AC9). They are held while pending, delivered on re-issue and discarded on invalidation. |
| `:1210` | medium | When the channel cannot open, or after a final close, `JoinAsync`/`SendChangesAsync`/`DrainAsync` wait until the Space is left | **Close** (AC1, AC3). Waits are bounded by the connection state. Closing a panel never hangs. |
| `:1212` | low | The outbox queue is unbounded | **Close** (AC9). The outbox is bounded; on overflow the connection closes `restarting`. |
| `:1213` | low | A connection accepted after `ApplicationStopping` is never sent `restarting` | **Close** (AC9). |
| `:1215` | low | `SendChangesAsync` spins on `Task.Yield` | **Close** (AC9). |
| `:1218` | low | An old connection's teardown settles the next Space's links (no generation guard) | **Close** (AC9). |
| `:1219` | low | An exception from an editor callback or a non-object frame ends the reconnect loop | **Close** (AC9). The code map found that a frame that does not parse throws `JsonException`, which is caught. A non-object frame and a throwing callback still fault the loop. |
| `:1220` | low | The backoff resets after any connect, and `role-changed` waits 1 s | **Close** (AC9). |
| `:1233` | medium | A Task deleted while the socket is down: the rejoin's `not-available` is dropped and `Settle` withdraws every pending change | **Close** (AC5). |
| `:1234` | medium | A batch that gets no answer is not retried until the person acts again | **Close** (AC4, AC9), with `:1182`. |
| `:1235` | low | Every join binds a new `TaskDescriptionOrigin` row that is never collected | **Half close, re-own the rest** (Q3). A rejoin after a reconnect reuses the identity it holds and binds no row. Collecting rows left by panel opens is re-owned to Lee with `:1157`. |
| `:1256` | low | `Diverged` is read by no test; `FakeSyncHub` lacks the refuse-all and fail-batch controls | **Close** (AC5, AC11). The hub gains drop, keep-down, refuse-upgrade, refuse-all and fail-batch controls. A case reads the re-bootstrap. |
| `:1263` | medium | A reconnect slower than the 5 s settle announces "Only you here" when nobody left | **Close** (AC7). |
| `:1268` | low | A hidden tab whose timers are throttled flaps in and out of Presence | **Close** (AC9, Q8). |

Also related and **not** 7.6's: `:587` (another participant's move is not pushed to an open Board; "flag to PM"). AC8 builds the ids-only notification that the Board summary needs, and the Refresh it offers shows the move. Add an UPDATED note to `:587` saying so. Applying a remote move live, without a Refresh, stays with epic 7 / PM. `:1273` (a deleted Task's Presence is not withdrawn) stays with epic 7.

## What already exists — do not rebuild it

| Concern | Where it lives today | What 7.6 does with it |
|---|---|---|
| Client channel | `Yello.Client/Sync/SyncConnection.cs`: scoped; `SpaceChanged` `:221-228`; `RunAsync` `:233-258` (backoff `[1,2,4,30]` s, `attempt = connected ? 0 : attempt` `:242`); `ConnectAndReadAsync` `:260-332` (rejoins with a bare `JoinFrame` `:284-287`, re-sends `present` `:290-295`, publishes `_socket` and `_opened` `:303-304`, then the teardown `:312-327`); `JoinAsync` `:122-142`; `SendChangesAsync` `:151-176` (the `Task.Yield` spin `:153-161`); `Purge` `:195-219`. **No connection state is visible from outside** (the class doc `:23-25` defers the message to 7.6). | Add a Space-scoped connection-state signal (Q2). Bound every wait by it. Add the generation guard. Consume rejoin answers. |
| Inbound | `SyncInbound.cs`: `ReadAsync` `:23-50` catches `WebSocketException`, `OperationCanceledException` and `JsonException` only (`:46`); `DispatchAsync` `:60-93` drops frames without a held `taskId` (`:75`); `Answer` `:109-124` (a rejoin's `joined` or `edit-refused` is dropped by `TrySetResult` on a completed `Join`, `:111-114`). | Route rejoin answers. Contain callback exceptions. Add the `tasks-changed` route (AC8). |
| Heartbeat | `SyncSockets.cs`: `Heartbeat` 30 s `:15`, `PresentHeartbeat` 3 s `:19`, `HeartbeatAsync` `:30-48`, `EndsForGood` `:122-127` (4403 and 4401 only). The client sends `ping` but never checks for a `pong`. | Add the inbound-silence deadline (AC1) and the `visibilitychange` handling (Q8). |
| Editor session | `Yello.Client/Components/DescriptionSession.cs`: `_pending`, `_flight`, `_early`; `LoadAsync` `:99-136` (joins, then `LoadReplica(joined.ReplicaId, joined.State)`; the REST fallback `:273-289` is unreachable while `JoinAsync` hangs); `SendAsync` `:187-197` (never sends an empty batch); `Settle` `:204-224` (a `refused` frame refuses every position, `:214`); `DrainAsync` `:232-243`; `Apply` `:258-271` (`Diverged` counted only); batch caps `:38-41`. | Becomes the durable buffer's content (AC3). Gains the rejoin and re-bootstrap paths (AC4, AC5). |
| Editor component | `DescriptionEditor.razor.cs`: `Absorb` `:94-105` and the 50 ms flush window `:227-254`; `FlushAsync` `:260-283` (a null answer returns with no reschedule, `:275-278`); `DisposeAsync` `:115-143` (**awaits `DrainAsync`, so closing the panel hangs while the channel is down**, `:130-133`); `DeletedAsync` `:199-214`. `DescriptionEditor.razor` (textarea while `Editing` `:34-42`; the deleted state shows `TaskDeletedWhileEditing` and the replica text as `<p>`, `:44-57`; `EditorsLimit` `:49-52`). | The deleted state is the pattern for "text stays visible and copyable" (AC6). The banner goes in the description region (AC2). |
| Presence | `TaskPresence.cs` (`Forget` `:109-118` clears others on socket end and raises `Changed`; `Purge` `:130-139`); `TaskDetail.Presence.cs` (5 s settle `:25`, 2 s typing suppression `:27`, `:91-121`); `BoardView.Presence.cs`; `PresenceIndicator.razor`. | Do not settle while the connection is down (AC7). |
| Board and List | `BoardView.razor` `LoadAsync` `:373-435` (REST only; transport/timeout/JSON → `OnRefused(null)` `:413-434`), `RereadBoardAsync` `:445-467`, `LiveAnnouncement` `:75`, `Say` (`.razor.cs`) `:498-505`, `board__notice` `role=status` `:101`, `Purge` `:359-371`. `TaskListView.razor.cs` `LoadAsync` `:176`, `RereadAsync` `:241`, `_announcement` `:517`. **No push of Task changes exists. The only Board push is `presence`.** | Add the disconnected notice, the reconnect Refresh and the summary (AC7, AC8). Reuse `RereadBoardAsync` and `RereadAsync` for Refresh. |
| Space purge | `Spaces/ActiveSpaceState.cs` `RegisterPurge` `:139-148`, `Purge` `:175-208`. Its remarks (`:53-56`) already say: "The FR-33 durable buffer lives in memory only. No second purge mechanism is added." Sign-out and Session end reach it through `SessionState.RegisterPurge` (`Program.cs:180-187`). A `4403`/`4401` close purges nothing today. | The buffer registers here (AC3). |
| Storage gates | `tests/Yello.Tests.Architecture/ClientStorageBanTests.cs`: IL scan plus wwwroot scan banning `localStorage`, `sessionStorage`, `indexedDB` and `openDatabase` (`:45-51`, `:57`, `:97`), with plants `:148`, `:195`. `ClientStaticStateGateTests(.Sync).cs`. `ActiveSpaceStateTests.cs`. | Already enforce AC3's storage half. Keep them green. Add a registration test for the buffer. |
| Host channel | `Yello.Host/Sync/SyncEndpoints.cs` `RunAsync` `:141-170` (no stopping check); `SyncConnection.cs` `Relay` `:147-153` (drops while `!lease.IsUsable`, and pending counts as not usable, `SyncLease.cs:151-160`), `ServeAsync` `:263-299`; `SyncOutbox.cs` `Channel.CreateUnbounded` `:19`, re-check at send `:98`; `SyncServices.cs:41` `ApplicationStopping.Register(registry.EndAll)`; `SyncLeaseRegistry.cs` `TryJoin` `:115-143`, `DecideAsync` (re-issue → `Reissue` + `Resnapshot`, which resends Presence only, `:296-297`), `EndAll` `:251-257`. | AC9's fixes. |
| Join and answer | `SyncFrameDispatcher.Joining.cs`: a **new replica id on every join** (`:80`), `JoinTaskDescriptionHandler` binds a `TaskDescriptionOrigin` row, `JoinedFrame(taskId, replicaId, state, version)` (`:96`), a missing Task gets `refused not-available` (`:87`). `SyncFrameDispatcher.Writing.cs` `ChangesAsync` `:27-80` (permission, then `not-joined`, then the caps; **no minimum count, so an empty `changes` with a version returns just `missing`**), `AnswerAsync` `:82-114`. `TaskDescriptionStore.cs` `JoinAsync` `:98-110`, `AppendAsync` `:112-145` (`missing` = `ChangesMissingFrom(client version)` `:139-144`). `DescriptionAdmission.cs` `BindAsync` `:98-116`, `AdmitAsync` `:58-92` (an already-held change is admitted and not appended, so a resend is exactly-once on the server). | Rejoin with the held identity (Q3). |
| Contracts | `Yello.Contracts/Sync/`: 15 frame types; `SyncCloseReasons` (4400, 4401, 4403, 4408, 4409, 4503); `SyncProtocol.Current = "yello.sync.v1"`; `SyncFrameCatalogue` (`join`, `changes` and `present` map to REST routes). `ProblemTypes.SyncNotJoined` `:657`, `BoundReached` `:135`, `NotAvailable` `:105`. | Additive changes only (Q1, Q3), each with an AD-8 note, as 7.4 and 7.5 did. |
| Merge | `ITextMergeStrategy` (`CreateReplica`, `LoadReplica`, `DecodeChange`, `DecodeVersion`); `ITextReplica` (`Apply` holds, `Admit` strict, `ChangesMissingFrom` "the reconnection exchange", `EncodeState`, `Withdraw` latest-first). **No tombstone collection.** | No port change is expected. If one becomes necessary, it is a conformance-suite change first (`TESTING-CONVENTIONS.md:944-946`). |
| Client fakes | `FakeSyncHub.cs` (`Upstream`/`Downstream` `:63-68`, `HoldEveryChangesFrame` `:74-112`, `ConnectAsync`, `Insert(…, relay:false)`, `Delete`, `EndTask`, `PresentElsewhere`, `PresentOn`, `TextOf`). It has **no drop, keep-down, refuse-upgrade, refuse-all or fail-batch control**. `FakeYelloApi.Sync.cs` (`DropTheNextChangesFrame` `:79` closes `restarting` with no answer; `CloseSync(code, reason)` `:149`; `RefuseTheNextJoinAtTheBound` `:73`; `HoldChangesFrameAsync`; `ArriveFromAnotherEditor`). `FakeYelloApi.TaskDescription.cs` `RefuseEveryChangeInTheNextBatch` (works over the socket, `:164-177`); `FailTheNextBatch` is REST only (`:143-148`). | Extend the hub (AC11). |
| Existing tests that this story changes deliberately | `DescriptionEditorTests.Sync.cs:232` `A_restarting_close_reconnects_rejoins_and_shows_nothing_new` asserts no new text after a `restarting` close. | Keep its meaning inside the grace period (Q4): a prompt reconnect shows nothing. Add a case where the channel stays down. Record the change in the Debug Log. |

## Story

As someone whose connection drops mid-sentence,
I want my words to arrive once when I come back,
So that a network fault costs me nothing.

## Acceptance Criteria

1. **The client knows when it is connected, and detects a loss promptly** (FR-33; AD-8, AD-10; ledger `:1210`; Q2, Q4).
   - A scoped, Space-scoped client service exposes the channel's state: **Connected** (the socket is open and `welcome` has been read), **Down** (lost, reconnecting with backoff), **Failed** (the reconnection window ran out, AC6), and **Ended** (a final close: `4403`, `4401`, a purge). It exposes a `Changed` event. It registers with `ActiveSpaceState.RegisterPurge`.
   - A loss is detected by any of three things:
     - the socket ends (a close frame, an exception);
     - **inbound silence**: no message (a `pong` or anything else) arrives within a deadline after the client's own `ping`. The deadline is **8 s while a Task is open** (the 3 s beat) and **65 s otherwise** (the 30 s beat). It is a client setting, so tests can lower it. It is implemented with `Task.Delay` or `CancelAfter`, never with a timer type, so `No_client_file_polls_on_an_interval` stays green. When it fires, the client closes the socket and reconnects;
     - the browser's `offline` event (a hint that brings detection forward; `online` triggers an immediate attempt).
   - `JoinAsync`, `SendChangesAsync` and `DrainAsync` never wait past a non-Connected state. Each returns "no answer" at once while Down, Failed or Ended. Closing a panel never hangs (`DisposeAsync`).

2. **While disconnected, the editor says so and keeps working** (FR-33, FR-31; `EXPERIENCE.md:109`, `:240`; Q4, Q5).
   - When the state is Down for longer than a short **grace period** (default 1 s, Q4), the description region shows **exactly** "Disconnected. Your changes are not yet sent." (`ClientCopy.resx`). This holds whether or not there are unsent changes, because the person may be about to type.
   - It is **not a modal**. It does not move focus. It does not block, disable or `readonly` the field. Typing continues against the local replica, which renders at once (AD-11), and every keystroke joins the buffer.
   - The copy never contains "held", "saved", "Retrying" or "Connection lost" (`EXPERIENCE.md:109`). A copy gate or a test asserts this against the resource value.
   - It is announced once, politely, at the transition (Q5). It is never repeated while the state stays Down.
   - When reconciliation completes (AC4), the banner is removed. If changes were unsent, a polite "Your changes are sent." is said once (Q5). It is said only after the server's `answer` admits them, **never** before authorisation has settled (`EXPERIENCE.md:242`).
   - **No merge prompt, no lock and no stale-content warning** appears at any point (M-10). The existing M-10 absence assertion is extended to the reconnect cases.

3. **The durable buffer: in memory, one Space, one Session, purged with the Space** (UX-DR31; AD-7; `EXPERIENCE.md:165`; ledger `:1210`; Q6).
   - The buffer holds, for each Task with unsent changes, its replica, its pending changes and its batch in flight. It lives in a **scoped client service** (for example `DescriptionBuffer`) that outlives the panel within the Space. Closing a panel while Down does not drop the text and does not hang. Reopening that Task's panel in the same Space and Session reattaches the same replica and its pending changes.
   - It is **in memory only**. No `localStorage`, `sessionStorage`, IndexedDB, `openDatabase`, Cache API or `BroadcastChannel`. `ClientStorageBanTests` already enforces the storage half; keep it green.
   - It is **scoped to one Space**: a Space switch, leaving the Space routes, sign-out, Session end and an Account switch purge it synchronously through `ActiveSpaceState.RegisterPurge`. No second purge mechanism.
   - It is **keyed to the Session**: it records the Session identity it was filled under (`SessionState`). If the identity differs when it would drain, it discards everything and sends nothing. A Session that ended never has its text submitted after re-authentication (`EXPERIENCE.md:250`).
   - A reload or a closed tab loses it. That is the honest consequence of the storage ban (Q6). Nothing claims otherwise.
   - Tests: an Architecture case (the buffer is scoped, registers its purge, and is not static); a client case (a Space switch while Down empties the buffer, and nothing is sent after returning to the first Space); a client case (closing and reopening the panel while Down keeps the text and sends it once on reconnect).

4. **Reconnection reconciles exactly once, and others' changes are present** (FR-33, NFR-4; M-6 INT, M-7; AD-11, AD-12; ledger `:1182`, `:1204`, `:1234`; Q3).
   - On reconnect the client rejoins each Task it buffers or has open, **with the replica identity and version it holds** (Q3). The server checks that the identity is bound to the same Account for that Task. It binds no new `TaskDescriptionOrigin` row, and its answer is consumed by the client, not dropped.
   - The client then applies the server's changes it lacks, and resends its pending changes **without waiting for a keystroke**. The resend's `answer` admits each pending change once (an already-held change is admitted and not appended, `DescriptionReplica.Admit`). Only newly appended changes are relayed, so nobody receives a change twice.
   - Result: every participant converges on the same text. The person's changes appear **exactly once**. Changes others made during the gap are present. An editor who does not type after reconnecting still receives the gap's changes (M-7).
   - **5 minutes (NFR-4, M-6 INT):** a Slices case holds one editor's socket closed while another editor appends a 5-minute workload (the merge suite's 1,500 edits per editor, scaled to what a Slices case can afford; record the figure). The offline editor also edits. On reconnection both converge with no loss and no duplication, checked against the text each side typed. The wall clock is not 5 minutes. The workload carries the duration, and the client's reconnection window (AC6) is at least 5 minutes.
   - Browser (M-7, FR-33): on `FakeSyncHub`, page A drops (the hub's drop control). Page A types while B types. A reconnects. Both pages show the same text, containing each typed run once. The clock is advanced with `page.Clock`, never slept.
   - An unanswered batch while Connected is resent when the next reconnect completes (`:1234`). An answer deadline (Q4) treats a batch with no answer as a lost connection, so the retry happens through reconnection and never through a retry timer on the batch.

5. **Every rejoin answer is handled, and a divergence re-bootstraps** (FR-33; ledger `:1184`, `:1208`, `:1233`, `:1256`).
   - `joined`: reconcile as in AC4.
   - `edit-refused bound-reached` (the 10-editor bound filled during the gap): the editor enters the reconciliation-failure state (AC6) with the bound's reason, and keeps the text. It never withdraws the pending changes silently.
   - `refused not-available` (the Task was deleted during the gap): the existing deleted state (`TaskDeletedWhileEditing`, "This Task was deleted. Your text below was not saved.") with the replica text, including unsent changes, kept as text. Nothing is withdrawn first.
   - `refused insufficient-role` or a `4409 role-changed`: the Role is reconciled through `ActiveSpaceState.ReconcileAsync`. A Viewer gets no editor, and the unsent text is kept and stated as not sent. The full demotion narration is 7.7's. 7.6 only guarantees that nothing is sent and nothing is lost from view.
   - A `4403 access-ended` or a `4401 session-ended` during the reconnect: Ended. Nothing is resent. **This is not** the reconciliation-failure state; 7.7 builds "Access ended." 7.6 leaves the text visible.
   - **Divergence** (`Diverged`, a server-admitted change the replica cannot apply): the client re-bootstraps. It rejoins for the full state, loads it under the **same** identity, and re-applies its own pending changes with `Apply`. If any cannot be applied, it enters the failure state with the pre-bootstrap text kept. A client test reads the re-bootstrap (the hub's refuse-all or a corrupt change injection), closing `:1256`'s first half.
   - **A buffered change refused after reconnection** (strict admission, AD-11): the pre-withdrawal text is kept in the failure state (AC6) and is not discarded silently. AD-11's "a refusal is reverted silently" stays true for changes typed while Connected. Record the distinction in an AD-11 note.

6. **When reconciliation cannot complete, the person is told, keeps the text, and the retry stops** (FR-33; M-8; `EXPERIENCE.md:241`; Q4, Q7).
   - Causes: the reconnection window ran out (still Down after the window; default **5 minutes**, never less, Q4); the failures in AC5; a re-bootstrap that cannot re-apply.
   - The description region states it explicitly in copy that does not promise application (Q7; recommended: "Your changes could not be sent. Your text is below; copy it to keep it."). The person's text stays **visible, focusable and selectable** as text (the 7.4 deleted-state pattern, a `<p>` or a `readonly` field, **never `inert` or `disabled`**). It is announced politely once.
   - **No silent retry forever.** While Down, reconnect attempts continue with the capped backoff only while the banner is on screen. When the window runs out, automatic attempts stop. A "Try again" button starts one attempt (and a fresh window if it succeeds). If Try again reconnects and reconciles, the failure state clears and the text is sent once.
   - The text is never silently discarded. It goes only with the Space purge (AC3), which happens on navigation the person chose, sign-out or Session end.
   - Slices (M-8, INT): the server side of every failure cause answers what AC5 expects (a rejoin at the bound gets `edit-refused`; a rejoin of a deleted Task gets `refused not-available`; a rejoin under an identity bound to another Account is refused and binds nothing).
   - Browser (M-8): one case per cause, each showing the copy, the text still selectable (its value equals the person's typing), and nothing sent after the failure until Try again.

7. **Non-editor surfaces degrade honestly** (UX-DR35; `EXPERIENCE.md:278`; ledger `:1263`; Q5, Q7, Q10).
   - On the Board and the List View, while the state is Down past the grace period, a non-modal status notice says that updates have stopped and what is stale (recommended: "Disconnected. Other people's changes and who is here are not being updated."). It sits in the page's existing `role=status` notice area, never a dialog. It never presents the frozen Board as current.
   - **Presence while Down**: counts are not cleared to "only you". The indicators are hidden (or marked stale, Q10) while Down. The panel's Presence debounce does not settle and does not announce while Down or before the reconnect's `presence` snapshot is read, so "Only you here" is never said because of a slow reconnect (`:1263`). After the snapshot, the normal 5 s settle runs from the restored baseline.
   - **After reconnection**, because changes made during the gap are unknown to this tab, the notice becomes a Refresh offer (recommended: "Reconnected. This Board may be out of date." with a Refresh button). Refresh rereads through `RereadBoardAsync` or `TaskListView.RereadAsync`. It never auto-reloads under the person's hands.
   - Space home and settings pages are out of scope (Q10): they hold no live content.
   - Browser: the Board notice appears on drop, Presence is not shown as "only you" across a slow reconnect (`page.Clock` past 5 s while Down, validated against a plant), and Refresh shows a change the fake made during the gap.

8. **Other Users' Task changes reach an open Board as a debounced summary, never per Task** (UX-DR38; `EXPERIENCE.md:256`; `epics.md:2654-2657`; Q1).
   - **Dominant finding:** nothing pushes other people's Task changes to a Board today, so the summary has no source. 7.6 adds the minimum (Q1 (a)). After the commit of any write that changes what a Board or List View shows (create, title, Status, due date, Labels, Assignee, position or reorder, move to another Project, delete, bulk move, Status removal migration), the Host publishes the changed Task ids at the transaction boundary. Every connection of **that Space** whose lease is usable receives `tasks-changed { taskIds }` through `Relay`.
   - The frame carries **Task ids only**: no title, no field, no author, no Project. A rolled-back write publishes nothing (the `TaskDeletionPublisher` precedent). Description appends do not publish (cards do not show the description).
   - The frame is outbound only and reaches no route. It is added to `SyncFrameTypes`, the vocabulary gate and the locked-shape snapshot, under `yello.sync.v1` with an AD-8 note.
   - **Client:** the Board and the List View collect ids from `tasks-changed` that are not the tab's own writes (Q1: ids this tab wrote whose answer arrived within the debounce are excluded). After a **5 s** debounce (cancellable `Task.Delay`, cancelled by the purge), they show the count visually with a Refresh button (recommended "{n} Tasks changed" / "1 Task changed", with plural forms per the copy gate) and announce that sentence **politely, once per settle**. **No per-Task announcement ever fires.** A code comment states why, in the code's own words: at 5,000 Tasks and 50 Sessions a per-Task announcement is a denial of service, while announcing nothing leaves the Board silently stale.
   - Refresh rereads and clears the summary. Nothing is applied to the Board without Refresh.
   - **Isolation:** a write in Space A sends `tasks-changed` to no connection of Space B, including a connection of the same Account. Prove it over the wire, validated against a **planted** signal (the same write is seen in A). Add the row to the isolation suite's Sync expectations without leaving it pending (GATE-003). Logs carry `SpaceId`, the frame type and the id count, never titles.
   - Browser: five remote changes within 5 s produce **one** utterance ("5 Tasks changed") and no per-Task utterance (validated against a plant). The tab's own edit produces no summary.

9. **Channel robustness** (AD-8, AD-10, AD-14; the ledger entries).
   - **Rejoin answers** (`:1208`, `:1233`) as in AC5.
   - **Relays while pending** (`:1209`): frames relayed to a connection whose lease is pending a decision are held in order (bounded, the same bound as the outbox) and delivered when the lease is re-issued. They are **discarded unread** when it is invalidated (AD-8: discarded, not queued, on an invalidated lease). This also covers `tasks-changed`. Slices cases cover both outcomes.
   - **Bounded outbox** (`:1212`): the outbox has a capacity (a `SyncOptions` value, default comfortably above a 10-editor burst plus Presence fan-out). On overflow the connection closes `4503 restarting`, and the client reconnects and reconciles. A Slices case: a peer that floods `ping` without reading is closed, and the Host's memory is not the assertion (the close is).
   - **Stopping** (`:1213`): a connection accepted after `ApplicationStopping` has fired is closed `restarting` at once (the registry remembers that it is stopping). A registry case.
   - **No spin** (`:1215`): `SendChangesAsync` waits on the state, never on `Task.Yield`.
   - **Generation guard** (`:1218`): an old socket's teardown never touches links, Presence or state of the next Space or the next connection.
   - **Containment** (`:1219`): an exception from an editor or Board callback, or a frame that is not a JSON object, is logged (console, no content) and skipped. The reconnect loop never faults.
   - **Backoff** (`:1220`): the backoff resets only after `welcome` has been read, not after the TCP open. `4409 role-changed` reconnects at once.
   - **Hidden tab** (`:1268`, Q8): when the document becomes hidden the tab sends `absent` and returns to the 30 s beat; when visible it re-sends `present` and checks the connection at once. A hidden tab therefore never flaps. Driven by the `visibilitychange` event, never a poll.
   - **Unanswered batch** (`:1182`, `:1234`): AC4's answer deadline.

10. **A failure that is not a refusal says so** (ledger `:369`, `:1186`; Q7).
    - `Home.razor`, `SpaceArrival` (`SpaceHome`), `BoardView.LoadAsync` and `TaskListView.LoadAsync`: a transport failure, a timeout, a `5xx` (including the `503 service-unavailable`) or a malformed answer shows a "could not reach" state (recommended: "Yello could not be reached." with a Try again button). It never shows the Space-boundary refusal ("Not available."). A `403`, `404` or `409` keeps today's refusal page byte for byte (AD-3: the boundary answer must not change, so no oracle is created).
    - The description read (`DescriptionEditor`): a failed read says the description could not be read, with Try again, for editors and Viewers alike. "No description." is shown only for a description that is really empty.
    - Browser cases with `FakeYelloApi` failing each request kind, and a case proving a `404` still shows "Not available.".

11. **Records and test support.**
    - `FakeSyncHub` gains: drop (close the routed socket without a close frame), keep-down (refuse every reconnect until released), refuse-upgrade, refuse-all (every change in the next batch) and fail-batch (no answer, then close). `FakeYelloApi.Sync.cs` gains keep-down for single-page cases. Document them in `TESTING-CONVENTIONS.md` with the rule that windows and debounces are driven by `page.Clock`, never by sleeping.
    - Additive dated notes in `ARCHITECTURE-SPINE.md`, in the form "Note (2026-12-xx, story 7.6, additive)":
      - **AD-8**: `tasks-changed`; the rejoin carrying identity and version; relays held while pending; the bounded outbox.
      - **AD-11**: refusals of buffered changes are stated, not silent; the re-bootstrap.
      - **AD-14**: the stopping check.
      - **AD-10**: the inbound-silence deadline and `visibilitychange` touch no database.
    - The ledger lines in the carried-in table, plus any new deferrals with owners.
    - Comments follow `CLAUDE.md`: why, not what. No story ids, AC ids, requirement ids or ledger lines in code.

## Tasks / Subtasks

- [x] **T1. Connection state and detection** (AC1, AC9)
  - [x] A scoped connection-state service (Connected/Down/Failed/Ended plus `Changed`), set from `ConnectAndReadAsync` (Connected after `welcome`) and `RunAsync`, and purge-registered.
  - [x] The inbound-silence deadline after each `ping`, as a client setting (8 s while a Task is open, 65 s otherwise). The `offline`/`online` and `visibilitychange` events go through a small JS module, with no polling.
  - [x] Bound `JoinAsync`/`SendChangesAsync`/`DrainAsync` by the state. Remove the `Task.Yield` spin. Add the generation guard to the teardown. Contain callback exceptions. Reset the backoff only after `welcome`. Reconnect at once on `4409`.
- [x] **T2. Contracts and Host** (AC4, AC8, AC9; Q1, Q3)
  - [x] `JoinFrame` gains optional `replicaId` and `version` (additive). `TasksChangedFrame(TaskIds)` and `SyncFrameTypes.TasksChanged`. Update `SyncChannelGateTests` (vocabulary, locked shapes) and add a contract gate that `tasks-changed` carries only `taskIds`.
  - [x] `JoinAsync` on the Host: with a `replicaId`, verify that the origin is bound to this Account for this Task. Reuse it, bind no row, and answer `joined` with that id and the state. Otherwise behave as today. A foreign or unknown identity is refused and binds nothing.
  - [x] A post-commit Task-change publisher (an Application port, an Infrastructure implementation beside `TaskDeletionPublisher`, and a Host fan-out through the registry and `Relay`). Called from every Board-visible write handler. A rollback publishes nothing.
  - [x] Relays held while pending (bounded), flushed on re-issue and dropped on invalidation. Bounded `SyncOutbox` with a `SyncOptions` capacity. The stopping flag in the registry and the check in `SyncSessionResult`.
- [x] **T3. Durable buffer and editor** (AC2, AC3, AC4, AC5, AC6)
  - [x] Move the session's replica, pending changes and flight into a scoped, purge-registered, Session-keyed buffer service. The editor attaches to it. `DisposeAsync` no longer awaits a drain while not Connected.
  - [x] Rejoin with identity and version. Consume `joined`, `edit-refused` and `refused` on rejoin. Apply what is missing and resend pending changes on reconnect. Add the answer deadline.
  - [x] Re-bootstrap on `Diverged`. Keep the pre-withdrawal text when a buffered change is refused.
  - [x] The banner, the "sent" confirmation, the failure state with Try again, and the 5-minute window. Copy goes in `ClientCopy.resx`.
- [x] **T4. Board and List** (AC7, AC8)
  - [x] The disconnected notice, Presence hidden while Down and not settled before the snapshot, and the reconnect Refresh offer.
  - [x] The `tasks-changed` route in `SyncInbound`, a scoped collector excluding the tab's own writes, the 5 s debounce, the summary with Refresh, and one polite utterance.
- [x] **T5. Not-a-refusal failures** (AC10): `Home`, `SpaceArrival`, `BoardView.LoadAsync`, `TaskListView.LoadAsync`, the description read.
- [x] **T6. Tests**
  - [x] Slices: the rejoin with identity (reuse, foreign refused, no row bound); the 5-minute workload reconnection (M-6 INT); others' changes present without typing (M-7); failure-cause answers (M-8); `tasks-changed` fan-out, rollback silence, and cross-Space absence with a plant; relays held while pending (re-issued and invalidated); the bounded outbox close; the stopping registry case.
  - [x] Isolation: the `tasks-changed` Space-boundary row, not pending.
  - [x] Architecture: the buffer's scope and purge registration; the copy-word gate for the banner (no "held"/"saved"); the `tasks-changed` contract gate; the existing storage and static-state gates green.
  - [x] Client: the `FakeSyncHub` controls; banner, grace and non-blocking typing; M-7 reconcile on two pages; the buffer surviving a panel close and purged by a Space switch; each failure cause with Try again; divergence re-bootstrap; Board notice, Presence across a slow reconnect, Refresh; the summary debounce with a plant; hidden-tab `absent`/`present`; not-a-refusal pages and the `404` control case; the revised `A_restarting_close_…` case.
- [x] **T7. Docs and ledger** (AC11).
- [x] **T8. Verify**
  - [x] `dotnet build Yello.slnx`: 0 warnings, 0 errors.
  - [x] Architecture whole. Isolation whole (a new frame and fan-out). Merge whole if anything in `Yello.Merge` changed. Slices filtered to `*Sync*`, `*ActiveSpaceEndpointTests*`, `*TaskEndpointTests*` and the write handlers that publish. Client filtered to `*DescriptionEditorTests*`, `*TaskDetailTests*`, `*BoardView*`/card classes, `*ListView*` and `*SpaceArrival*`/`*Home*` classes.
  - [x] Then **one** full run without the browser suite (`-p:YelloSkipBrowserSuite=true`, `--max-parallel-test-modules 1`), in the background, logged to `artifacts/test-runs/7-6-reconcile-after-a-disconnection-develop.log`.

### Review Findings

Code review 2026-12-12 (bba19b0..c54989b; Blind Hunter, Edge Case Hunter, Acceptance Auditor). 58 raw findings, deduplicated to 1 decision (decided by Lee: (b), applied as a 15th patch), 14 patches, 21 low-severity deferrals and 5 dismissed.

- [x] [Review][Decision] A failure that cannot be retried freezes the Task's description until the Space is left — After a refused resend or a rebuild that cannot re-apply, the session keeps `Unsent` with `Retryable=false`. `Settled` is then false for good, so `DescriptionBuffer.Release` never drops it, and `SessionFor` hands it to every reopened panel. The description shows the failure text, has no Try again and cannot be edited in this tab until the Space is purged. AC6 says the text "goes only with the Space purge", so the literal spec wants this. Options: (a) keep it as it is (spec-literal); (b) release the failed session once the panel that showed the failure closes, so reopening the Task starts a fresh session (the person was told to copy the text, and closing the panel is their choice); (c) add a "Continue editing" control beside the failure that discards the held text and starts afresh. Recommendation: (b). **Decided by Lee (2026-12-12): (b)**, applied as a patch: `DescriptionBuffer.Drop` once the panel that showed the failure closes. Test: `DescriptionEditorTests.A_failure_that_cannot_be_retried_is_let_go_when_its_panel_closes`.
- [x] [Review][Patch] A batch settled twice when the panel closes with a batch out: `DrainAsync` and `FlushAsync` both settle it, so `_pending.RemoveRange` runs twice and drops unsent changes or throws [Yello.Client/Components/DescriptionSession.cs:298, :314]
- [x] [Review][Patch] A refused resend sets `Unsent` without leaving the lease, so the next reconnect's rebuild clears the failure text without a word [Yello.Client/Components/DescriptionSession.cs:516]
- [x] [Review][Patch] A refused rejoin with nothing unsent says "Your changes could not be sent", over an empty text when the panel was opened while down; Try again after that leaves `Unsent = ""` for good; a rebuild that cannot bootstrap shows nothing [Yello.Client/Components/DescriptionSession.cs:388, :433]
- [x] [Review][Patch] `_rebuilding` is set only after the rejoin is sent (its answer can be taken for a reconnect's), and it outlives a connection that drops before the answer (the next reconnect is then taken for a rebuild) [Yello.Client/Components/DescriptionSession.cs:478]
- [x] [Review][Patch] A description read that times out (`TaskCanceledException` from `HttpClient`) says "No description." [Yello.Client/Components/DescriptionRead.cs:40]
- [x] [Review][Patch] Refresh clears the "may be out of date" notice before the reread, and a failed reread leaves the stale Board looking current [Yello.Client/Components/SyncNotice.razor:98]
- [x] [Review][Patch] The List View's Refresh (and its page reads) turns a network failure or a 5xx into the Space refusal "Not available." [Yello.Client/Components/TaskListView.razor.cs:282, :315, :382]
- [x] [Review][Patch] On the Board's cold load a Labels read that answers 5xx still raises the Space refusal [Yello.Client/Components/BoardSpaceLists.cs:69]
- [x] [Review][Patch] Removing a Member unassigns their Tasks with no `tasks-changed` [Yello.Infrastructure/Persistence/MembershipStore.Assignees.cs:129]
- [x] [Review][Patch] A server that closes welcomed sockets `restarting` again and again (outbox overflow) is reconnected to with no backoff, in a loop [Yello.Client/Sync/SyncReconnect.cs:62]
- [x] [Review][Patch] A socket that opens but never sends `welcome` hangs the reconnect for good: no deadline, and `Lost()` cannot reach it [Yello.Client/Sync/SyncSockets.cs:157]
- [x] [Review][Patch] The Role is never reconciled from the channel: a Role lowered during the gap (or a `4409`) reaches `ActiveSpaceState` only on some later REST answer [Yello.Client/Sync/SyncConnection.cs:389]
- [x] [Review][Patch] The M-10 absence assertion (`ForbiddenSignalsAsync`) is not run in the reconnect cases [tests/Yello.Tests.Client/DescriptionEditorTests.Reconnect.cs]
- [x] [Review][Patch] Comments added by this diff cite story, AC, open-question and test-design ids [Yello.Client/Components/BoardView.razor:448, Yello.Client/Components/SpaceArrival.razor:255, :267, Yello.Client/Pages/Home.razor, tests/Yello.Tests.Client/DescriptionEditorTests.Reconnect.cs, DescriptionEditorTests.BoardReconnect.cs, DescriptionEditorTests.Unreachable.cs, tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Reconnect.cs]
- [x] [Review][Defer] The buffer records no Session identity and checks none before a drain; protection rests on the Session purge running first [Yello.Client/Components/DescriptionBuffer.cs:45] — deferred, low severity
- [x] [Review][Defer] The client rebuilds from the full `joined` state, while the Slices M-6/M-7 cases prove the catch-up from `answer.missing`; the Host never reads `join.version` [Yello.Host/Sync/SyncFrameDispatcher.Joining.cs:87] — deferred, low severity
- [x] [Review][Defer] No test asserts that a rebuild keeps the replica's counter at or above every change it sent [Yello.Client/Components/DescriptionSession.cs:384] — deferred, low severity
- [x] [Review][Defer] A Label renamed or deleted publishes no `tasks-changed` for the cards that carry it [Yello.Infrastructure/Persistence/LabelStore.cs:148] — deferred, low severity
- [x] [Review][Defer] Refresh rereads the Board's columns but not its Labels or Assignee candidates [Yello.Client/Components/BoardView.razor:471] — deferred, low severity
- [x] [Review][Defer] Own-write ids are all taken at each settle, so a write's frame that lands after an unrelated settle is counted as someone else's, and a failed write is recorded as the tab's own [Yello.Client/Sync/TaskChanges.cs, Yello.Client/Spaces/SpaceWrites.cs] — deferred, low severity
- [x] [Review][Defer] A change typed after the reconnect, refused in the same batch as the resent ones, ends the session in the failure state [Yello.Client/Components/DescriptionSession.cs:516] — deferred, low severity
- [x] [Review][Defer] A first join whose connection drops before `joined` leaves `LoadAsync` waiting until the Space is left (the rejoin still loads the editor) [Yello.Client/Sync/SyncConnection.cs:183] — deferred, low severity
- [x] [Review][Defer] The outbox now waits on a pending lease decision, so a slow Membership read can trip the client's 10 s answer deadline [Yello.Host/Sync/SyncOutbox.cs] — deferred, low severity
- [x] [Review][Defer] Each frame that overflows the outbox starts its own `Task.Run(End)` [Yello.Host/Sync/SyncConnection.cs] — deferred, low severity
- [x] [Review][Defer] When the window runs out with pending changes, the failure copy sits over a field that still takes typing, unlike a rejoin failure's `<p>` [Yello.Client/Components/DescriptionEditor.razor.cs:108] — deferred, low severity
- [x] [Review][Defer] The Board and List View now have two `role=status` regions side by side, the page's notice and `SyncNotice` [Yello.Client/Components/BoardView.razor:109] — deferred, low severity
- [x] [Review][Defer] A Viewer is told "Your changes are not yet sent." while disconnected [Yello.Client/Components/DescriptionEditor.razor.cs:122] — deferred, low severity
- [x] [Review][Defer] The Board's and List View's could-not-reach state has no status role, heading or focus, unlike `UnreachableSurface` [Yello.Client/Components/BoardView.razor:77] — deferred, low severity
- [x] [Review][Defer] Presence stays unknown after the channel ends for good, until the next purge [Yello.Client/Sync/TaskPresence.cs] — deferred, low severity
- [x] [Review][Defer] A purge leaves `SyncStatus` at Opening, not Ended as AC1's model names [Yello.Client/Sync/SyncStatus.cs] — deferred, low severity
- [x] [Review][Defer] A `Wake` during an attempt skips the next backoff once [Yello.Client/Sync/SyncReconnect.cs:19] — deferred, low severity
- [x] [Review][Defer] A 200 with a null Board body leaves the skeleton up [Yello.Client/Components/BoardView.razor:439] — deferred, low severity
- [x] [Review][Defer] Try again pressed twice runs two cold loads at once [Yello.Client/Components/BoardView.razor:457, TaskListView.razor.cs:216] — deferred, low severity
- [x] [Review][Defer] `TaskChanges.Settled` is never read, and `SyncInbound` logs through `Console.WriteLine` [Yello.Client/Sync/TaskChanges.cs, Yello.Client/Sync/SyncInbound.cs:205] — deferred, low severity
- [x] [Review][Defer] Two connections of one Account can rejoin under one identity (a stale socket the server has not yet timed out) [Yello.Host/Sync/SyncFrameDispatcher.Joining.cs:123] — deferred, low severity

## Dev Notes

### The shape of the story in one paragraph

Today the client reconnects silently, ignores what the rejoin tells it, waits forever when the channel is down, and loses or strands the editor's unsent text when the panel closes. 7.6 gives the channel a visible state. It keeps each Task's replica and pending changes in an in-memory, Space-scoped, Session-keyed buffer that outlives the panel. It rejoins with the identity and version it holds, takes what it missed, and resends what it typed, which the server already admits exactly once. It tells the person, without blocking them, when their changes are not yet sent, and tells them plainly when they cannot be. The Board and List View stop pretending to be live while disconnected. A minimal ids-only push gives them the debounced "N Tasks changed" summary that UX-DR38 asks for.

### Dominant finding: the Board summary has no source

AC8 ("other Users' edits arriving on the Board… a debounced summary") presupposes a push of Task changes to an open Board. None exists. The only Board push is `presence` (7.5). The ledger has flagged it since story 2.x (`deferred-work.md:587`: "No Epic 7 story names Board push of a remote move today… flag to PM"). The story cannot meet AC8 without adding a source. Q1 (a) adds the smallest honest one: ids only, post-commit, through `Relay`, summarised and never applied. It is a new outbound frame and a new cross-connection fan-out, so it is an **isolation surface** (AC8's isolation proof). That is the riskiest part of the story.

### Second finding: the merge already does the hard part

The server admits a resent change at most once (`DescriptionReplica.Admit` skips held changes, and the relay sends only what was appended). `ChangesMissingFrom(version)` is the reconnection exchange, and M-6's UNIT half is green. What is missing is client plumbing: consuming the rejoin, resending without a keystroke, surviving a panel close, and saying what is happening. Do not change `Yello.Merge` unless a conformance case proves a need. If one does, the case comes first.

### Contradictions found (recorded; resolve only as stated)

- **C1. "Durable" vs the storage ban.** The buffer may not use Web Storage or IndexedDB (`EXPERIENCE.md:165`, `epics.md:2647`). So "durable" can only mean "survives the reconnection window within this tab", not a reload. Resolved by Q6 (a).
- **C2. Session expiry keeps text, but the purge destroys the buffer** (`EXPERIENCE.md:250` vs `:165`). Resolved by Q6 (a): the text stays visible while its surface is on screen; the buffer is never submitted under another Session; restoring text after re-authentication is not built (it would need storage the ban forbids).
- **C3. "Buffer" means two things.** `EXPERIENCE.md:256` and `epics.md:2657` ("leaves the buffer silently stale") mean the Board's cached data, not FR-33's buffer. AC7 and AC8 address the former; AC3 the latter.
- **C4. Surfaces.** `EXPERIENCE.md:278` lists Space home too; the epic AC names Board and List View. Resolved by Q10.
- **C5. A refusal after reconnect vs "never silently discarded".** AD-11's note says a refusal is reverted silently. FR-33 forbids silent discard of unsynchronised text. Resolved in AC5: text typed while disconnected and then refused is kept in the failure state; refusals while Connected stay silent. Record it in an AD-11 note.
- **C6. Re-admission on reconnect.** A reconnect re-passes the 10-editor and 50-Session bounds (AD-25). A reconnect refused at the bound is a reconciliation failure, not a silent degradation (AC5, NFR-8: "degrade visibly").
- **C7. The window.** NFR-4 says "up to 5 minutes". Without tombstone collection the server can reconcile any gap. So the 5 minutes is the **minimum** reconnection window, and the point where automatic retry stops (AC6). It is not a point after which reconciliation becomes impossible.

### Open questions

Each has a recommendation, which is the default. The dev phase decides each as a reversible, recorded decision in Completion Notes and the Change Log. None is [LEE], except that Q9 hands an entry to Lee.

1. **The source of the Board summary** (AC8; dominant finding).
   - **(a) Recommended:** an outbound `tasks-changed { taskIds }` frame, published after commit by every Board-visible write, fanned out through `Relay` to the Space's usable leases. Ids only. The client summarises it with a 5 s debounce and a Refresh button, and excludes its own writes (ids it wrote whose answer arrived within the debounce).
   - (b) Exclude the author's connections on the server instead (like Presence's own-Account rule). Cost: the person's other tab would be silently stale, which AC7/AC8 forbid.
   - (c) Build nothing and drop AC8's summary to a new story. Cost: an AC of this story unmet; `:587` stays open with PM.
   - (d) Apply remote changes live on the Board. Cost: a much larger story (merging into optimistic Board state, moves, deletes). Refresh-to-see is what UX-DR38 asks for.
2. **The connection-state signal** (AC1).
   - **(a) Recommended:** a new scoped service (for example `SyncStatus`), written only by `SyncConnection`, read by the editor, Board and List. Connected only after `welcome`.
   - (b) Expose state on `SyncConnection`. Cost: S1200 coupling on a type already near the limit, and every reader depends on the whole channel.
3. **How a rejoin reconciles** (AC4; `:1204`, `:1235`).
   - **(a) Recommended:** `join` gains optional `replicaId` and `version`. The Host reuses a held identity that is bound to the same Account for the Task, binds no row, and answers `joined` as today. The client keeps its replica and immediately sends its pending changes, or an empty `changes` with its version, whose `answer.missing` carries the gap. That is one round trip and no new answer frame. Rows from panel opens still accumulate; re-own their collection to Lee with `:1157`.
   - (b) Rejoin bare, take the new identity and full state, rebuild the replica from it, and re-apply pending changes. Cost: the pending changes are under the old identity, which then lives on in the log; a full-state transfer per reconnect; a row per reconnect.
   - (c) An explicit `resync` frame pair. Cost: two new frames for what `changes` already answers.
4. **Timings** (AC1, AC2, AC4, AC6).
   - **(a) Recommended:** a banner grace of **1 s** (a prompt `restarting` reconnect shows nothing, keeping `A_restarting_close_…` meaningful); an inbound-silence deadline of **8 s** with a Task open and **65 s** otherwise; an answer deadline of **10 s**; a reconnection window of **5 minutes**, after which automatic retry stops. All are client settings, so tests lower them or drive them with `page.Clock`.
   - (b) No grace. Cost: a banner flashes on every Host restart.
   - (c) No window; retry forever with the banner visible. Cost: the AC says "never auto-retries silently forever"; a visible banner is arguably not silent, but a person who walks away returns to a tab still trying.
5. **Politeness of connectivity notices** (AC2, AC7).
   - **(a) Recommended:** polite, said once per transition: on entering Down after the grace, on "sent" after reconciliation (only if there were unsent changes), on Failed. Not suppressed while typing: unlike Presence, it changes the meaning of what the person is typing. Never assertive; assertive is reserved for permission changes (UX-DR38).
   - (b) Silent banner only. Cost: a screen-reader user typing does not learn their words are not being sent.
6. **What "durable" means** (AC3; C1, C2).
   - **(a) Recommended:** in-memory, scoped, outlives the panel, purged with the Space, keyed to the Session, lost on reload. Nothing claims it survives a reload.
   - (b) Survive a reload through some browser store. Cost: forbidden by UX-DR31 and the storage gates.
7. **Copy** (AC2, AC6, AC7, AC8, AC10). Fixed by the epic: "Disconnected. Your changes are not yet sent." Recommended for the rest (terse, no apology, `EXPERIENCE.md:99`; never "held" or "saved" as a promise):
   - sent: "Your changes are sent."
   - failure: "Your changes could not be sent. Your text is below; copy it to keep it." with "Try again";
   - Board/List while Down: "Disconnected. Other people's changes and who is here are not being updated.";
   - after reconnect: "Reconnected. This Board may be out of date." / "…This list may be out of date." with "Refresh";
   - summary: "{n} Tasks changed" / "1 Task changed" with "Refresh";
   - not reachable: "Yello could not be reached." with "Try again";
   - failed description read: "The description could not be read." with "Try again".
   Record any change in the Completion Notes. The colour is never danger (`DESIGN.md:322`, `:501`); the copy carries the signal.
8. **The hidden tab** (AC9; `:1268`).
   - **(a) Recommended:** on `visibilitychange` to hidden, send `absent` and use the 30 s beat; on visible, send `present` and check the connection. A hidden tab is not "here".
   - (b) Keep it present and raise `PresenceSilence` for hidden tabs. Cost: the server cannot tell a hidden tab from a dropped one, and NFR-3's 10 s would be missed for real drops.
9. **Tombstones and origin rows** (`:1157`, `:1180`, `:1235`).
   - **(a) Recommended:** do not collect in 7.6. Re-own `:1157` and the editor half of `:1180` to **Lee**: collection needs a causal-stability rule and a conformance change, and today's cost is within budget. Rows from panel opens (`:1235`'s remainder) go with them. 7.6 stops the per-reconnect rows (Q3).
   - (b) Collect tombstones older than the window. Cost: a client away longer than the window would have to re-bootstrap and might lose its pending changes, which turns a recoverable gap into data loss.
10. **Presence and surfaces while Down** (AC7; C4).
    - **(a) Recommended:** hide Presence indicators while Down (stale Presence is worse than none), never settle or announce before the reconnect's snapshot; the notice and Refresh on the Board and List View only. Space home and settings hold no live content.
    - (b) Show Presence marked stale. Cost: a new visual state with no DESIGN.md token.
11. **Scope.** This story is large.
    - **(a) Recommended:** keep it whole. Order the work T1 → T3 → T2 (join) → T4 (notice) → T2/T4 (`tasks-changed`) → T5, so the P0 reconnection path lands first.
    - (b) Split `tasks-changed` and the summary (AC8) into a new story. Cost: an epic AC moves; that needs a sprint change, which is Lee's to approve. If the dev phase concludes it must split, it stops and records the split as a blocker rather than deciding it.

### Architecture compliance (must)

- **AD-7 / UX-DR31**: nothing Space-scoped in `localStorage`, `sessionStorage`, IndexedDB or any browser store. `ClientStorageBanTests` stays green.
- **AD-8**: every frame is judged against the lease. `tasks-changed` and held relays go through `Relay`, so a pending lease holds and an invalidated one discards. Nothing authored after invalidation is admitted (AD-9): the buffer is never drained onto a lease that was not authorised afresh.
- **AD-10**: no database on a timer. The deadlines, the grace, the debounce and the window are in memory, through `Task.Delay`/`CancelAfter`. `No_production_code_runs_on_a_timer_or_as_a_hosted_service` and `No_client_file_polls_on_an_interval` stay green.
- **AD-11**: local edits render without waiting for the network, Connected or not. The client is never the arbiter: the resend is judged by `Admit`.
- **AD-12**: one merge implementation; no concrete merge type in client or Host code beyond what exists.
- **AD-14 / AD-25**: one replica, no backplane. The publisher fans out in-process. A reconnect re-passes the bounds.
- **AD-3 / AD-20**: the boundary refusal body is unchanged (AC10). A foreign identity on `join` is refused byte-identically to an unknown one.
- **NFR-6 / I-17**: logs carry `SpaceId`, frame type, `TaskId` and counts. No text, title, name, email or id list.
- **No new NuGet package and no new project.** No EF migration expected (Q3 reuses the existing origin table). Stop and record it if one becomes necessary.

### Traps

- **T1. Do not show success before authorisation.** "Your changes are sent." only after an `answer` on a lease authorised by this connection's `welcome`. A `4403` during reconnect must never show "sent" first (`EXPERIENCE.md:242`).
- **T2. Purge order.** The buffer purges synchronously in `ActiveSpaceState.Purge`, before any render. A drain racing a purge must check the generation and the Session key before sending.
- **T3. Withdraw is latest-first.** A refused buffered change can drag later pending changes with it (`DescriptionSession.Withdraw`). Capture the text before withdrawing, for the failure state.
- **T4. The same identity, never a reset counter.** Reusing a replica identity is safe only with the replica that owns its counter (7.1's identity rule). A re-bootstrap loads the server state under the same identity and must keep the counter at least as high as any change it sent. Assert it.
- **T5. Two tabs of one Account** hold different identities. Never reuse an identity across tabs; the Host check is per Account and Task, and the client only offers the identity it holds.
- **T6. `TaskCard.ShouldRender`** compares `CardInputs`. A hidden-while-Down Presence must reach it, or cards keep stale counts.
- **T7. `SyncInbound` drops frames without an editor link.** `tasks-changed` needs its own route, as `presence` did.
- **T8. Playwright and routed sockets.** A page load that unloads a routed socket breaks Playwright 1.62's connection (`TESTING-CONVENTIONS.md`). Drop the socket through the hub, never through a navigation. `page.Clock` also drives the heartbeat, the flush window and the Presence settle; advance it deliberately.
- **T9. Planted violations** are restored from saved content in a `finally`, never with `git checkout`, `git restore` or `git reset`.
- **T10. Leftover `Yello.Host.exe`** locks the build. Check `Get-Process Yello.Host`.
- **T11. Timing cases** go in a `DisableParallelization` collection. Never `Task.Delay` to synchronise a test. Races are forced on `LCK_M_%` or the Memberships lock.

### Testing requirements

| Case group | Suite | Level | Priority | Requirement traits |
|---|---|---|---|---|
| 5-minute workload reconnection, no loss, no duplication | Slices | INT | P0 | FR-33, NFR-4, M-6, AD-12 |
| Others' changes present after reconnect, without typing | Slices, Client | INT, E2E | P0 | FR-33, M-7 |
| Failure causes answered and stated; text kept; Try again | Slices, Client | INT, E2E | P0 | FR-33, M-8 |
| Rejoin with held identity; foreign identity refused; no row bound | Slices | INT | P1 | AD-8, AD-11 |
| `tasks-changed` never crosses a Space (plant) | Isolation, Slices | INT | P1 | AD-20, UX-DR38 |
| Relays held while pending; bounded outbox; stopping | Slices | INT | P1 | AD-8, AD-14, V-13 |
| Banner copy, grace, non-blocking typing, no merge prompt | Client | E2E | P1 | FR-33, FR-31, M-10 |
| Buffer survives panel close; purged by Space switch; Session-keyed | Client, Architecture | E2E, ARCH | P1 | UX-DR31, AD-7 |
| Board/List notice, Presence across a slow reconnect, Refresh | Client | E2E | P1 | UX-DR35, NFR-9 |
| Summary debounce, one utterance, own writes excluded (plant) | Client | E2E | P1 | UX-DR38, X-7 |
| Not-a-refusal pages; `404` unchanged | Client | E2E | P2 | AD-3, UX-DR35 |
| Hidden tab, backoff, containment, generation guard | Client | E2E | P2 | AD-8, FR-32 |

- **ATDD:** build, then confirm the new scaffolds are discovered with a filtered run or `--list-tests`. No full run.
- **Develop:** affected classes while iterating; Architecture and Isolation whole; then one full run without the browser suite, in the background.
- **Review:** one final full run including the browser suite.
- Reuse `MigratedDatabaseFixture`, `HostPool`, the isolation world, `ClientSurfaceFixture`, `FakeSyncHub` and `SyncWire`. Add no container-backed fixture.

### Previous story intelligence (7.5, 7.4, 7.3)

- New frames are additive under `yello.sync.v1`, with an AD-8 note and the locked-shape snapshot updated. Frame types are `public static` properties in Contracts (S2339). Outbound-only frames are not catalogued.
- 7.5's dominant finding is the model here: a client heartbeat plus a server deadline through `CancelAfter`, reset per message, met NFR-3 inside AD-10. The inbound-silence deadline is the client's mirror of it.
- 7.5's review patched a panel opened or closed during a reconnect (`SyncSockets.PresenceSince`). The buffer and rejoin must follow the same "say the difference after the socket is published" rule.
- 7.5's review re-sends the Presence snapshot to a re-issued lease (`Resnapshot`). The held relays (AC9) complement it; do not send both for Presence.
- S1200 (class coupling) shaped 7.4 and 7.5. Expect partial classes and new small types rather than growing `SyncConnection`, `DescriptionSession` or `BoardView`.
- 7.3's and 7.4's final runs caught browser classes the filtered runs skipped. Include the panel, card, list and arrival classes. A low-memory kill means rerun once alone before calling it real.
- 7.4's P-7 budget is a frame count on the keystroke path. The buffer must add no .NET call on `input`.

### Git intelligence

- `d07d36c` (7.5 review): an ended lease no longer re-enters Presence (`SyncLease.HasEnded`), `PresenceSince` after publish, `Resnapshot` on re-issue.
- `8f80fa8` (7.5 dev): Presence frames, `TaskPresence`, the 3 s beat, `SyncOptions.PresenceSilence`.
- `91f0bd9` (7.4 review): appends read only the batch's origins. `a3278b0` (7.4 dev): strict admission, origin binding, `task-deleted`, `FakeSyncHub`.

### Latest technical specifics

- No version changes. Playwright 1.62.0: `page.Clock` (`InstallAsync` before load, `RunForAsync`/`FastForwardAsync`) drives Blazor WebAssembly's `Task.Delay`. `BrowserContext.SetOfflineAsync` emulates the `offline` event, but **routed** WebSockets (`RouteWebSocketAsync`) are under the fake's control, so drop them through the hub.
- `ClientWebSocket` in WebAssembly has no keep-alive of its own, which is why the client needs its own inbound-silence deadline.
- `System.Threading.Channels.Channel.CreateBounded` with `BoundedChannelFullMode.Wait` and `TryWrite` lets the outbox detect overflow without blocking the publisher.

### Project Structure Notes

- **New (expected):** `Yello.Contracts/Sync/TasksChangedFrame.cs`; a client state service (for example `Yello.Client/Sync/SyncStatus.cs`); a buffer service (for example `Yello.Client/Components/DescriptionBuffer.cs` or `Yello.Client/Sync/`); a Board/List change collector (for example `Yello.Client/Sync/TaskChanges.cs`); a connectivity notice component; an Application port and Infrastructure publisher for Task changes (beside `TaskDeletionPublisher`); Host fan-out in a `SyncLeaseRegistry` partial; test classes as in T6.
- **Changed:** `JoinFrame.cs`, `SyncFrameTypes.cs`; Host `SyncConnection.cs`, `SyncOutbox.cs`, `SyncOptions.cs`, `SyncEndpoints.cs`, `SyncLeaseRegistry.cs`, `SyncFrameDispatcher.Joining.cs`; `TaskDescriptionStore.cs`/`DescriptionAdmission.cs` (reuse); the Board-visible write handlers; client `SyncConnection.cs`, `SyncInbound.cs`, `SyncSockets.cs`, `SyncEditorLink.cs`, `TaskPresence.cs`, `DescriptionSession.cs`, `DescriptionEditor.razor(.cs)`, `TaskDetail.Presence.cs`, `BoardView.razor(.cs)`, `TaskListView.razor(.cs)`, `Home.razor`, `SpaceArrival.razor`, `Program.cs`, `ClientCopy.resx`, `components.css`; `SyncChannelGateTests`; `FakeSyncHub.cs`, `FakeYelloApi.Sync.cs`; isolation rows; `ARCHITECTURE-SPINE.md`, `TESTING-CONVENTIONS.md`, `deferred-work.md`.
- **Variance:** none expected. Stop and record it if a migration, a merge-port change or a new package becomes necessary.

### References

- `_bmad-output/planning-artifacts/epics.md:136`, `:157`, `:275`, `:279`, `:282`, `:326`, `:391`, `:487`, `:2412`, `:2421-2422`, `:2615-2657` (story), `:2690-2693` (7.7's disconnected removal)
- `_bmad-output/planning-artifacts/prds/prd-YelloBMAD-2026-08-15/prd.md:94`, `:113`, `:551-559` (FR-31), `:570-577` (FR-33), `:584-587`, `:706-714` (NFR-3, NFR-4), `:736-749` (NFR-8), `:819`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md:130`, `:132-138`, `:144-149`, `:155-157`, `:161-164`, `:168-171`, `:175-178`, `:182-185`, `:279-280`, `:331`, `:336`
- `_bmad-output/planning-artifacts/ux-designs/ux-YelloBMAD-2026-08-18/EXPERIENCE.md:99`, `:109`, `:158-168`, `:227-242`, `:248-256`, `:278`, `:381-390`, `:394-404`; `DESIGN.md:322`, `:360`, `:464-476`, `:491-492`, `:501`, `:508`
- `_bmad-output/specs/spec-yello/SPEC.md:164-166`; `acceptance-criteria.md:330-334`; `quality-budgets.md:36-40`; `harness-constraints.md:22`
- `_bmad-output/planning-artifacts/implementation-readiness-report-2026-08-22.md:512`, `:542`, `:610-613`
- `_bmad-output/test-artifacts/test-design-qa.md:169`, `:183`, `:206`, `:293-298`, `:353`, `:357`, `:360`; `test-design-architecture.md:216`, `:287`
- `tests/TESTING-CONVENTIONS.md:34-42`, `:88-208`, `:360-364`, `:397-409`, `:804-814`, `:915-946`, `:964-999`, `:1001-1036`
- `_bmad-output/implementation-artifacts/7-1-the-merge-port-and-its-conformance-suite.md` (M-6/M-7/M-8 split), `7-3-the-sync-channel-that-carries-no-authority.md` (reconnect loop, close codes), `7-4-edit-a-description-at-the-same-time-as-someone-else.md` (strict admission, deleted state), `7-5-see-who-else-is-here.md` (Presence, review findings)
- `_bmad-output/implementation-artifacts/deferred-work.md:369`, `:587`, `:1157`, `:1180`, `:1182`, `:1184`, `:1186`, `:1204`, `:1208`-`:1210`, `:1212`, `:1213`, `:1215`, `:1218`-`:1220`, `:1233`-`:1235`, `:1256`, `:1263`, `:1268`

### ATDD artifacts - red-phase scaffolds already in the tree

Checklist: `_bmad-output/test-artifacts/atdd-checklist-7-6-reconcile-after-a-disconnection.md`. It names the stand-ins
develop replaces: the `SyncWire.Rejoin`, `TasksChangedType` and `TaskIdsIn` literals, the reflection on
`SyncFrameTypes.TasksChanged`, `TasksChangedFrame`, `JoinFrame.ReplicaId`/`Version` and `SyncOptions.OutboxCapacity`,
the fakes' `tasks-changed` literal, and the Q7 copy constants.

| File | Cases | ACs |
|---|---|---|
| `tests/Yello.Tests.Isolation/IsolationCases.Sync.cs` (`ISO-SYNC-TASKS-CHANGED-OWN-OTHER-SPACE`, expectation `TasksChangedStaysInItsSpace` in `SyncCases.cs`) | 1 row, pending until 7.6 | AC8 |
| `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Reconnect.cs` | 7 facts + 1 theory (4 rows) skipped; 1 theory (2 rows) active | AC4, AC5, AC6, AC8 |
| `tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.Reconnect.cs` | 3 skipped, 1 active | AC9 |
| `tests/Yello.Tests.Architecture/ReconnectionContractGateTests.cs` | 2 skipped | AC4, AC8 |
| `tests/Yello.Tests.Architecture/ReconnectionClientGateTests.cs` | 2 skipped, 1 active oracle | AC2, AC3 |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Reconnect.cs` | 15 skipped | AC1-AC6, AC9 |
| `tests/Yello.Tests.Client/DescriptionEditorTests.BoardReconnect.cs` | 4 skipped | AC7, AC8 |
| `tests/Yello.Tests.Client/DescriptionEditorTests.Unreachable.cs` | 1 theory (2 rows) + 1 fact skipped, 1 active | AC10 |

The fakes (AC11) gained additive controls in `FakeYelloApi.Sync.cs` and `FakeSyncHub.cs`.

Green today, left active as standing regression gates:
- `A_rejoin_after_the_gap_is_answered_with_the_failure_the_gap_left` (bound, deleted).
- `A_relay_while_the_lease_is_pending_is_discarded_when_the_lease_ends`.
- `The_connectivity_copy_matcher_reports_each_banned_word_in_a_plant`.
- `A_Board_the_Space_refuses_still_shows_Not_available`.

Activation order:
1. The isolation row together with `Tasks_changed_in_one_Space_never_reaches_a_socket_in_another_Space_of_the_same_Account`. This tests the riskiest assumption: the new fan-out's Space boundary.
2. `ReconnectionContractGateTests`.
3. The other Slices AC8 cases.
4. The Slices rejoin identity cases, then M-7, then M-6.
5. `SyncLeaseRegistryTests.Reconnect`.
6. `ReconnectionClientGateTests`.
7. The Client partials, in this order: `Reconnect`, `BoardReconnect`, `Unreachable`.

When these activate, amend these gates in the same change:
- `SyncChannelGateTests`.
- `LocalisationGateTests`.
- `DescriptionEditorTests.Sync` `A_restarting_close_reconnects_rejoins_and_shows_nothing_new` (Q4).

Activate one at a time, confirm it fails for the stated reason, then implement. A scaffold that is wrong is corrected
and the correction recorded in the Debug Log, not deleted.

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (bmad-dev-story, unattended story cycle).

### Debug Log References

- Iteration logs: `artifacts/test-runs/7-6-iter-slices.log`, `7-6-iter-slices-sync.log`, `7-6-iter-isolation.log`, `7-6-iter-client-scaffolds.log`, `7-6-iter-client-fixes.log`, `7-6-iter-client-affected.log`, `7-6-iter-client-editor.log`. Full run: `artifacts/test-runs/7-6-reconcile-after-a-disconnection-develop.log`.
- Activation followed the ATDD order. Each scaffold was activated, failed for its stated reason, then passed.
- Scaffold corrected: `A_change_the_editor_cannot_apply_re_bootstraps_it_and_keeps_its_pending_text`. `RelayAheadOfItsCause` cannot force a re-bootstrap: the merge's `Apply` holds a change that arrives before its cause and converges once the cause comes in an answer's `missing`, so the case would pass with no re-bootstrap. The hub gains `RelayACorruptChange` (admits a change, relays bytes no replica can read) and the case uses it. `RelayAheadOfItsCause` stays, its summary corrected.
- Scaffold corrected: `ReconnectionClientGateTests` (static-field check) now skips compiler-generated types: the cached factory delegate of the buffer's registration names the buffer in its type but holds none.
- Existing gate corrected: `MergePortGateTests` counted `GetRequiredService<ITextMergeStrategy>` (a resolve, in the buffer's factory) as a registration; it now counts the `Add` family only.
- Existing gate tripped: `ClientStaticStateGateTests` flagged a static backoff array; replaced by a computed backoff.
- Existing browser cases amended to the new behaviour: `A_failed_batch_is_kept_and_sent_again_with_the_next` (the dropped batch is now resent by the reconnect without a keystroke) and `SpaceDeleteTests` switcher-failed cases (Home now says "Yello could not be reached." with Try again instead of "Not available."). `A_restarting_close_reconnects_rejoins_and_shows_nothing_new` summary amended (Q4).
- Fake corrected: `FakeYelloApi.Sync` counted only page-initiated closes (Playwright calls a route's close handler only for those), so `OpenSyncSockets` never came back to 1 after a fake-initiated close.
- Code review: the first review full run failed 5 `TouchDragTests` cases (reproduced alone). They install the fake without its sync channel, so the Board's new `SyncNotice` said "Disconnected…" mid-case, changing the announcements one case compares and shifting the 375px layout another drags over. The cases now use `InstallWithSyncAsync`. A Refresh wired as a plain delegate also rendered nothing until the Board's own `StateHasChanged`, caught by `The_Board_says_it_has_stopped_updating_and_offers_Refresh_after_the_reconnect`.
- Bugs found by the browser cases and fixed: the rejoin's flush ran on the read loop and blocked it until the answer deadline; a socket given up on was aborted without a close; "Your changes are sent." showed after a reconnect inside the grace.

### Completion Notes List

- All 11 ACs implemented. Host/contracts: `tasks-changed` ids-only frame and post-commit publisher, rejoin with identity and version, relays held while pending, bounded outbox, stopping check. Client: `SyncStatus` with grace, silence deadline, backoff and 5-minute window; `DescriptionBuffer` (scoped, purged with the Space and the Session) holding sessions across a closed panel; rebuild on rejoin and on divergence; stated failures with Try again; Board/List `SyncNotice` (disconnected, reconnected + Refresh, debounced "N Tasks changed"); Presence hidden while unknown; `visibilitychange`/`online` via `connectivity.js`; could-not-reach surfaces on Home, arrival, Board, List and the description read.
- Decision (cut if unwanted): Q1 (a) - ids-only `tasks-changed` to the whole Space audience, the author included; the client leaves out its own writes, recognised from the write path's `tasks/{id}` (`OwnTaskWrites`).
- Decision (cut if unwanted): Q2 (a) - one scoped `SyncStatus` service holds the connection state.
- Decision (cut if unwanted): Q3 (a) - the rejoin carries `replicaId` and `version`; the client rebuilds from the `joined` state, with no extra `changes` frame.
- Decision (cut if unwanted): Q4 (a) - grace 1 s; silence 8 s with a Task open, 65 s otherwise; answer 10 s; window 5 min; backoff 1/2/4/30 s reset after `welcome`; `4409`/`4503` reconnect at once, only after a welcomed socket.
- Decision (cut if unwanted): Q5 - each state is said politely, once per transition; "sent" only after a stated disconnect.
- Decision (cut if unwanted): Q6 - the buffer is in memory only.
- Decision (cut if unwanted): Q7 - the copy as recommended.
- Decision (cut if unwanted): Q8 (a) - a hidden tab sends `absent`.
- Decision (cut if unwanted): Q9 (a) - `:1157`, `:1180` (editor half) and the rest of `:1235` re-owned to Lee.
- Decision (cut if unwanted): Q10 (a) - Presence hidden while Down and until the reconnect's snapshot.
- Decision (cut if unwanted): Q11 (a) - the story kept whole; AC8 fitted.
- Decision (cut if unwanted): Try again is offered for retryable failures (the window, the bound), not for a refused resend.
- Decision (Lee, code review 2026-12-12): Review Findings option (b) refines AC6's "goes only with the Space purge" for a failure that cannot be retried: once the panel that showed it closes, the held text is let go and reopening the Task starts a fresh session. A retryable failure, and a failure no panel has shown, are still held until the Space purge.
- Known limits (deferred, `epic 7`): a blip inside the grace offers no Refresh; the tab's own create may be summarised (the `Location` header is not exposed cross-origin).

### File List

- `Yello.Application/Tasks/ITaskChanges.cs`
- `Yello.Application/Tasks/JoinTaskDescription/JoinTaskDescriptionHandler.cs`
- `Yello.Client/Components/BoardView.razor`
- `Yello.Client/Components/DescriptionBuffer.cs`
- `Yello.Client/Components/DescriptionEditor.razor`
- `Yello.Client/Components/DescriptionEditor.razor.cs`
- `Yello.Client/Components/DescriptionRead.cs`
- `Yello.Client/Components/DescriptionSession.cs`
- `Yello.Client/Components/IDescriptionView.cs`
- `Yello.Client/Components/SpaceArrival.razor`
- `Yello.Client/Components/SyncNotice.razor`
- `Yello.Client/Components/TaskDetail.Presence.cs`
- `Yello.Client/Components/TaskListView.razor`
- `Yello.Client/Components/TaskListView.razor.cs`
- `Yello.Client/Components/UnreachableSurface.razor`
- `Yello.Client/Localisation/ClientCopy.resx`
- `Yello.Client/Pages/Home.razor`
- `Yello.Client/Program.cs`
- `Yello.Client/Spaces/OwnTaskWrites.cs`
- `Yello.Client/Spaces/SpaceWrites.cs`
- `Yello.Client/Sync/ConnectivityEvents.cs`
- `Yello.Client/Sync/SyncConnection.cs`
- `Yello.Client/Sync/SyncEditorLink.cs`
- `Yello.Client/Sync/SyncFrames.cs`
- `Yello.Client/Sync/SyncInbound.cs`
- `Yello.Client/Sync/SyncOutcome.cs`
- `Yello.Client/Sync/SyncReconnect.cs`
- `Yello.Client/Sync/SyncSockets.cs`
- `Yello.Client/Sync/SyncState.cs`
- `Yello.Client/Sync/SyncStatus.cs`
- `Yello.Client/Sync/SyncTimings.cs`
- `Yello.Client/Sync/TaskChanges.cs`
- `Yello.Client/Sync/TaskPresence.cs`
- `Yello.Client/wwwroot/css/components.css`
- `Yello.Client/wwwroot/js/connectivity.js`
- `Yello.Contracts/Sync/JoinFrame.cs`
- `Yello.Contracts/Sync/SyncFrameTypes.cs`
- `Yello.Contracts/Sync/TasksChangedFrame.cs`
- `Yello.Domain/Tasks/ITaskDescriptionLog.cs`
- `Yello.Host/Sync/SyncConnection.cs`
- `Yello.Host/Sync/SyncEndpoints.cs`
- `Yello.Host/Sync/SyncFrameDispatcher.Joining.cs`
- `Yello.Host/Sync/SyncFrameDispatcher.cs`
- `Yello.Host/Sync/SyncLeaseInvalidation.cs`
- `Yello.Host/Sync/SyncLeaseRegistry.TaskChanges.cs`
- `Yello.Host/Sync/SyncLeaseRegistry.cs`
- `Yello.Host/Sync/SyncLog.cs`
- `Yello.Host/Sync/SyncOptions.cs`
- `Yello.Host/Sync/SyncOutbox.cs`
- `Yello.Host/Sync/SyncServices.cs`
- `Yello.Infrastructure/Persistence/CommitHooks.cs`
- `Yello.Infrastructure/Persistence/DescriptionAdmission.cs`
- `Yello.Infrastructure/Persistence/MembershipActiveSpaceResolver.cs`
- `Yello.Infrastructure/Persistence/ProjectStatusStore.cs`
- `Yello.Infrastructure/Persistence/SpaceDefaultStatusRemovalStore.cs`
- `Yello.Infrastructure/Persistence/TaskAssignmentStore.cs`
- `Yello.Infrastructure/Persistence/TaskDescriptionRejoins.cs`
- `Yello.Infrastructure/Persistence/TaskStatusMigration.cs`
- `Yello.Infrastructure/Persistence/TaskStore.cs`
- `Yello.Infrastructure/TaskDescriptionServices.cs`
- `Yello.Infrastructure/Tasks/TaskChangePublisher.cs`
- `Yello.Infrastructure/Persistence/MembershipStore.cs`
- `Yello.Infrastructure/Persistence/MembershipStore.Assignees.cs`
- `Yello.Infrastructure/Persistence/MembershipStoreChanges.cs`
- `Yello.Client/Components/BoardSpaceLists.cs`
- `_bmad-output/implementation-artifacts/7-6-reconcile-after-a-disconnection.md`
- `_bmad-output/implementation-artifacts/deferred-work.md`
- `_bmad-output/implementation-artifacts/sprint-status.yaml`
- `_bmad-output/planning-artifacts/architecture/architecture-YelloBMAD-2026-08-17/ARCHITECTURE-SPINE.md`
- `tests/TESTING-CONVENTIONS.md`
- `tests/Yello.Tests.Architecture/MergePortGateTests.cs`
- `tests/Yello.Tests.Architecture/ReconnectionClientGateTests.cs`
- `tests/Yello.Tests.Architecture/ReconnectionContractGateTests.cs`
- `tests/Yello.Tests.Architecture/SyncChannelGateTests.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.BoardReconnect.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.Reconnect.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.Sync.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.Unreachable.cs`
- `tests/Yello.Tests.Client/DescriptionEditorTests.cs`
- `tests/Yello.Tests.Client/FakeSyncHub.cs`
- `tests/Yello.Tests.Client/FakeYelloApi.Sync.cs`
- `tests/Yello.Tests.Client/SpaceDeleteTests.cs`
- `tests/Yello.Tests.Client/TouchDragTests.cs`
- `tests/Yello.Tests.Isolation/IsolationCases.Sync.cs`
- `tests/Yello.Tests.Shared/SyncWire.cs`
- `tests/Yello.Tests.Slices/Spaces/ResolveActiveSpace/ActiveSpaceEndpointTests.Reconnect.cs`
- `tests/Yello.Tests.Slices/Sync/SyncLeaseRegistryTests.Reconnect.cs`

## Change Log

- 2026-12-12: Story created (create-story). Dominant finding: AC8's Board summary has no source, because nothing pushes other people's Task changes; Q1 (a) adds an ids-only `tasks-changed` frame (a new isolation surface). Second finding: the server already admits resends exactly once, so reconciliation is client plumbing, a rejoin carrying the held identity and version, and an in-memory Space-scoped, Session-keyed buffer. 11 open questions with recommendations, none [LEE] (Q9 re-owns tombstone collection to Lee). Ledger entries folded: `:369`, `:1157`, `:1180`, `:1182`, `:1184`, `:1186`, `:1204`, `:1208`-`:1210`, `:1212`, `:1213`, `:1215`, `:1218`-`:1220`, `:1233`-`:1235`, `:1256`, `:1263`, `:1268`. No migration expected.
- 2026-12-12: Implemented (dev-story). Host: `tasks-changed`, rejoin with identity, relays held while pending, bounded outbox, stopping check. Client: connection state, durable buffer, reconcile and stated failures, Board/List notice and summary, could-not-reach surfaces. 22 ledger lines updated; 3 new deferrals. Status: done.
- 2026-12-12: Code review (bmad-code-review). 58 raw findings: 15 patched (14 plus Lee's decision (b) on a failure that cannot be retried, which refines AC6's "goes only with the Space purge"), 21 deferred as low, 5 dismissed. Dominant finding: a batch settled twice when the panel closed with a batch out, dropping unsent changes. Status: done.
